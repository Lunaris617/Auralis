using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace Auralis.App;

// Keep this per-user preference separate from portable mixer scenes.
// Login launches this console directly or through its administrator-registered task.
internal static class ConsoleStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Auralis";
    private static readonly string Exe = Path.Combine(AppContext.BaseDirectory, "Auralis.exe");
    private static readonly string LegacyDirectCommand = "\"" + Exe + "\"";
    private static readonly string DirectCommand = LegacyDirectCommand + " --startup";
    private static readonly string TaskName = "Auralis-ConsoleStartup-" + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
    private static readonly string LegacyScheduledCommand = "\"" + Path.Combine(Environment.SystemDirectory, "schtasks.exe") + "\" /Run /TN \"" + TaskName + "\"";

    private static readonly string ScheduledCommand = LegacyDirectCommand + " --startup-task";

    // The GUI login entry asks Windows for the existing per-user task without
    // opening a console. The task itself always runs Auralis with --startup.
    internal static void RunRegisteredTask()
    {
        if (Command != ScheduledCommand) throw new InvalidOperationException("没有为当前用户登记 Auralis 登录任务。");
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        scheduler.Connect();
        dynamic task = scheduler.GetFolder(@"\").GetTask(TaskName);
        task.Run(null);
    }

    private static string SelectCommand(object? configuredTask) =>
        configuredTask is string task && string.Equals(task, TaskName, StringComparison.OrdinalIgnoreCase)
            ? ScheduledCommand : DirectCommand;

    private static string Command
    {
        get
        {
            using var settings = Registry.CurrentUser.OpenSubKey(@"Software\Auralis");
            return SelectCommand(settings?.GetValue("ElevatedStartupTask"));
        }
    }

    public static bool Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return Matches(key?.GetValue(ValueName));
    }

    private static bool Matches(object? value) =>
        value is string text &&
        (string.Equals(text, DirectCommand, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(text, LegacyDirectCommand, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(text, LegacyScheduledCommand, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(text, ScheduledCommand, StringComparison.OrdinalIgnoreCase));

    public static void Write(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (key.GetValue(ValueName) is { } existing && !Matches(existing))
            throw new InvalidOperationException("已有其他 Auralis 启动项，请先在 Windows 中检查其路径。");
        if (enabled)
        {
            if (!File.Exists(Exe)) throw new FileNotFoundException("找不到 Auralis.exe，无法启用登录启动。");
            if (Command.Length > 260) throw new InvalidOperationException("程序路径过长，无法添加到 Windows 启动项。");
            key.SetValue(ValueName, Command, RegistryValueKind.String);
        }
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

public sealed partial class MainWindow
{
    private bool _forceAutoStart;
    private Action<bool> _writeConsoleStartup = ConsoleStartup.Write;

    private void ReadConsoleStartup()
    {
        try { _forceAutoStart = ConsoleStartup.Read(); }
        catch (Exception error)
        {
            _forceAutoStart = false;
            ShowNotice("无法读取 Windows 启动项，本次仅检查驱动。" + error.Message, true);
        }
    }

    private UIElement BuildStartupPanel()
    {
        const string description = "登录后在托盘启动，等待虚拟端点就绪并自动重连一次音频引擎。";
        var toggle = new ToggleButton
        {
            Style = (Style)FindResource("ConsoleStartupSwitch"),
            IsChecked = _forceAutoStart, ToolTip = description, Margin = new Thickness(12, 0, 0, 0)
        };
        AutomationProperties.SetName(toggle, "强制自启动");
        AutomationProperties.SetHelpText(toggle, description);
        toggle.Click += (_, _) =>
        {
            var enabled = toggle.IsChecked == true;
            try
            {
                _writeConsoleStartup(enabled);
                _forceAutoStart = enabled;
                ShowNotice(enabled ? "已开启强制自启动，下次登录 Windows 时在托盘启动并自动连接音频。" : "已关闭强制自启动。驱动异常时可手动重载。");
            }
            catch (Exception error)
            {
                toggle.IsChecked = _forceAutoStart;
                ShowNotice("无法更改强制自启动。" + error.Message, true);
            }
        };

        var row = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(Studio.Icon("power", 16, Teal));
        var label = Studio.Label("强制自启动", 13, strong: true);
        label.Margin = new Thickness(7, 0, 0, 0);
        title.Children.Add(label);
        var hint = Studio.Label(description, 12, Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 5, 0, 0);
        var copy = new StackPanel();
        copy.Children.Add(title);
        copy.Children.Add(hint);
        row.Children.Add(copy);
        return new Border
        {
            Background = Panel, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 10, 0, 0), Child = row
        };
    }
}