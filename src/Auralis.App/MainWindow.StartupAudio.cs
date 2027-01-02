using System.IO;
using System.Text.Json;
using Auralis.Core;

namespace Auralis.App;

public sealed partial class MainWindow
{
    private bool _startupAudioRecoveryRequested;
    private int _startupEngineRestarts;
    private int _startupExpectedEndpoints;
    private int _startupAvailableEndpoints;

    private int CountVirtualEndpoints() => _devices
        .Where(device => VirtualDeviceNaming.TryParse(device.IdentityName, out var role, out _) &&
            device.IsCapture == (role == VirtualDeviceRole.Bus))
        .Select(device => { VirtualDeviceNaming.TryParse(device.IdentityName, out var role, out int index); return (role, index); })
        .Distinct().Count();

    private async Task CompleteLoginAudioStartupAsync()
    {
        if (_startupAudioRecoveryRequested) return;
        _startupAudioRecoveryRequested = true;
        var driver = await _driverRecoveryClient.ReadStatusAsync();
        _startupExpectedEndpoints = driver?.Devices.Count ?? 0;
        var result = await StartupAudioRecovery.RunAsync(
            () =>
            {
                // PnP readiness precedes AudioEndpointBuilder publishing active endpoints.
                // RefreshDevices also replaces the list captured by the window constructor.
                RefreshDevices(allowWhileBusy: true);
                _startupAvailableEndpoints = CountVirtualEndpoints();
                WriteStartupState("waiting-for-endpoints");
                return Task.FromResult(new StartupAudioState(driver?.Ready ?? true, driver?.RebootRequired ?? false,
                    _startupExpectedEndpoints, _startupAvailableEndpoints));
            },
            async () =>
            {
                RebuildMixer();
                _startupEngineRestarts++;
                WriteStartupState("reconnecting-engine");
                // Existing serialized transitions perform the same stop/reopen as the button.
                // The driver is checked again without another automatic reload attempt.
                await RestartEngineAsync();
                RefreshDevices(allowWhileBusy: true);
            },
            () => _engine.GetStatus().IsRunning,
            () => _closing || _driverRecoveryBlocked || !_engineRequested);
        if (result.Status == "endpoints-timeout")
            ShowNotice($"等待虚拟音频端点超时（{_startupAvailableEndpoints}/{_startupExpectedEndpoints}）。请从托盘打开控制台查看驱动状态。", true);
        else if (result.Status == "engine-failed" && result.Error is not null)
            ShowNotice("自动连接音频引擎失败。" + result.Error, true);
        WriteStartupState(result.Status, result.Error);
        UpdateTrayStatus();
    }

    private void WriteStartupState(string stage, string? error = null)
    {
        if (_smokeTesting) return;
        try
        {
            var engine = _engine.GetStatus();
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Auralis");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "startup-status.json"), JsonSerializer.Serialize(new
            {
                time = DateTimeOffset.Now, processId = Environment.ProcessId, stage,
                loginStartup = _loginStartup, trayAvailable = _trayIcon?.IsAvailable ?? false,
                windowVisible = IsVisible, engineRunning = engine.IsRunning, driverLabel = _driverState.Text,
                expectedEndpoints = _startupExpectedEndpoints, availableEndpoints = _startupAvailableEndpoints,
                connectedVirtualStreams = engine.Devices?.Count(device => device.IsVirtualBridge) ?? 0,
                engineRestarts = _startupEngineRestarts, driverBlocked = _driverRecoveryBlocked,
                engineMessage = engine.Message, error
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception) { /* Diagnostics must not prevent audio startup. */ }
    }
}
