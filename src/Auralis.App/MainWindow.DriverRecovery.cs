using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Auralis.App;

public sealed partial class MainWindow
{
    private DriverRecoveryClient _driverRecoveryClient = new();
    private Func<bool> _hasCustomHooks = () => CustomHooksData.Encoded.Length != 0;
    private Task? _driverRecoveryFlow;
    private bool _driverRecoveryInProgress;
    private bool _driverRecoveryBlocked;
    private readonly Button _driverRetryButton = Button("重试加载驱动");

    private UIElement BuildDriverRecoveryStatus()
    {
        var row = new Grid(); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _status.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(_status);
        _driverRetryButton.Visibility = Visibility.Collapsed; _driverRetryButton.FontSize = 12; _driverRetryButton.Padding = new Thickness(7, 1, 7, 1);
        _driverRetryButton.MinHeight = 30; _driverRetryButton.Margin = new Thickness(0, 2, 2, 0);
        _driverRetryButton.ToolTip = "通过 Windows 设备管理器的正常 PnP 流程重新加载一次，只处理异常的 Auralis 设备。";
        AutomationProperties.SetName(_driverRetryButton, "重试加载驱动");
        _driverRetryButton.Click += async (_, _) => await RetryDriverAsync();
        Grid.SetColumn(_driverRetryButton, 1); row.Children.Add(_driverRetryButton);
        return row;
    }

    private async Task RetryDriverAsync()
    {
        try { await RequestDriverCheckAsync(restart: true, allowReload: true); }
        catch { /* Engine transitions already report failures in the console. */ }
    }

    private Task StartEngineWithDriverRecoveryAsync(bool restart) =>
        RequestDriverCheckAsync(restart, allowReload: !restart && _forceAutoStart);

    private Task RequestDriverCheckAsync(bool restart, bool allowReload)
    {
        // The complete check/reload/start flow is shared by Loaded, tray and retry buttons.
        if (_driverRecoveryFlow is { IsCompleted: false }) return _driverRecoveryFlow;
        return _driverRecoveryFlow = StartEngineWithDriverRecoveryCoreAsync(restart, allowReload);
    }

    private async Task StartEngineWithDriverRecoveryCoreAsync(bool restart, bool allowReload)
    {
        if (_closing || AudioConfigurationSuppressed) return;
        // Software-engine verification may start its generated-buffer worker, never a helper process.
        if (_smokeTesting)
        {
            if (restart) await ExecuteAudioTransitionAsync(() => Task.CompletedTask);
            else await StartEngineWithoutDriverRecoveryAsync();
            return;
        }
        _driverRecoveryInProgress = true; _engineRequested = false; _busy = true;
        _status.Text = "正在检查虚拟声卡驱动…"; _status.Foreground = Amber; UpdateActions();
        bool ready = false;
        try
        {
            await (_configurationApplies?.DrainAsync() ?? Task.CompletedTask);
            await _engineTransitions.WaitAsync();
            try
            {
                if (_closing) return;
                var status = await _driverRecoveryClient.ReadStatusAsync();
                if (_closing) return;
                if (status is null || (status.Ready && !status.RebootRequired)) ready = true;
                else
                {
                    await _engine.StopAsync(); _running = false;
                    if (_closing) return;
                    if (!status.CanRestart || status.RebootRequired) { ShowDriverRecoveryFailure(status); return; }
                    if (!allowReload)
                    {
                        ShowDriverRecoveryFailure(status, "驱动未启动，请点击“重试加载驱动”。");
                        return;
                    }
                    _status.Text = "正在重新加载虚拟声卡驱动…";
                    ShowNotice("检测到虚拟声卡驱动异常，正在请求 Windows 正常重新加载一次。");
                    int exitCode;
                    try { exitCode = _forceAutoStart && _hasCustomHooks()
                        ? await _driverRecoveryClient.RestartWithCustomHooksAsync()
                        : await _driverRecoveryClient.RestartAsync(); }
                    catch (Win32Exception error) when (error.NativeErrorCode == 1223)
                    {
                        ShowDriverRecoveryFailure(null, "已取消驱动重载授权（Windows 1223）；点击“重试加载驱动”可重新尝试。"); return;
                    }
                    if (_closing) return;
                    var after = await _driverRecoveryClient.ReadStatusAsync();
                    if (_closing) return;
                    RefreshDevices(allowWhileBusy: true); RebuildMixer();
                    if (exitCode == 0 && after is { Ready: true, RebootRequired: false }) ready = true;
                    else { ShowDriverRecoveryFailure(after ?? status, $"驱动重载后未能正常启动（安装助手退出码 {exitCode}）。"); return; }
                }
                if (ready)
                {
                    if (status is not null && !await RestorePendingChannelNamesAsync()) { ready = false; return; }
                    if (_closing) return;
                    _driverRecoveryBlocked = false; _driverRetryButton.Visibility = Visibility.Collapsed;
                    RefreshDevices(allowWhileBusy: true); RebuildMixer();
                }
            }
            finally { _engineTransitions.Release(); }
        }
        catch (Exception error)
        {
            if (!_closing) ShowDriverRecoveryFailure(null, "驱动检查或重新加载失败：" + error.Message);
        }
        finally
        {
            _driverRecoveryInProgress = false; _busy = false;
            if (!_closing) { UpdateStripWidths(); UpdateActions(); }
        }
        if (!ready || _closing) return;
        if (restart) await ExecuteAudioTransitionAsync(() => Task.CompletedTask);
        else await StartEngineWithoutDriverRecoveryAsync();
    }

    private async Task<bool> RestorePendingChannelNamesAsync()
    {
        try
        {
            if (!await _driverRecoveryClient.HasPendingChannelNamesAsync()) return true;
            if (_closing) return false;
            _status.Text = "正在恢复 Windows 通道名称…";
            int code = await _driverRecoveryClient.RestoreChannelNamesAsync();
            if (_closing) return false;
            var status = await _driverRecoveryClient.ReadStatusAsync();
            if (status is { RebootRequired: true })
            {
                ShowDriverRecoveryFailure(status, "通道名称已保留，重新启动 Windows 后可继续恢复。");
                return false;
            }
            if (code != 0 || status is not { Ready: true, RebootRequired: false })
                throw new InvalidOperationException($"恢复通道名称未完成（安装助手退出码 {code}）。" + status?.DescribeFailure());
            if (await _driverRecoveryClient.HasPendingChannelNamesAsync())
                throw new InvalidOperationException("仍有待恢复的通道名称，请检查设备后重试。");
            return true;
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223)
        {
            ShowChannelNameRecoveryFailure("已取消通道名称恢复授权（Windows 1223），名称记录已保留。点击“重试加载驱动”可继续。");
        }
        catch (Exception error)
        {
            ShowChannelNameRecoveryFailure("通道名称记录已保留。" + error.Message + " 点击“重试加载驱动”可继续。");
        }
        return false;
    }

    private void ShowChannelNameRecoveryFailure(string reason)
    {
        _driverRecoveryBlocked = true;
        _engineRequested = false;
        _driverRetryButton.Visibility = Visibility.Visible;
        _status.Text = "通道名称尚未恢复";
        _status.Foreground = Amber;
        ShowNotice(reason, true);
    }

    private void ShowDriverRecoveryFailure(DriverRecoveryStatus? status, string? reason = null)
    {
        _driverRecoveryBlocked = true; _engineRequested = false;
        _driverRetryButton.Visibility = Visibility.Visible;
        _status.Text = status?.HasSignatureFailure == true ? "Windows 无法验证驱动签名（Code 52）" : reason?.StartsWith("已取消", StringComparison.Ordinal) == true ? "已取消驱动重载" : "虚拟声卡驱动未能加载";
        _status.Foreground = Amber;
        ShowNotice(string.Join("；", new[] { reason, status?.DescribeFailure() }.Where(text => !string.IsNullOrWhiteSpace(text))), true);
    }
}
