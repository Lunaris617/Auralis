using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Auralis.App;

public sealed record DriverRecoveryDevice(string InstanceId, bool Present, bool Started, uint ProblemCode, uint Status, string? Error = null, bool RestartAttempted = false);
public sealed record DriverRecoveryStatus(bool AllStarted, bool RebootRequired, IReadOnlyList<DriverRecoveryDevice> Devices)
{
    public bool Ready => AllStarted && Devices.Count > 0 && Devices.All(device => device.Present && device.Started && device.ProblemCode == 0 && string.IsNullOrWhiteSpace(device.Error));
    public bool CanRestart => Devices.Any(device => device.Present && !device.Started);
    public bool HasSignatureFailure => Devices.Any(device => device.ProblemCode == 52);

    public string DescribeFailure()
    {
        var details = Devices.Where(device => !device.Present || !device.Started || device.ProblemCode != 0 || !string.IsNullOrWhiteSpace(device.Error))
            .Select(device => $"{device.InstanceId}：{(!device.Present ? "设备不存在，请重新安装" : device.ProblemCode == 52 ? "Windows 无法验证驱动签名（Code 52）" : $"设备未正常启动（Code {device.ProblemCode}）")}；PnP Status 0x{device.Status:X8}" + (string.IsNullOrWhiteSpace(device.Error) ? "" : "；" + device.Error));
        string message = string.Join("；", details);
        if (string.IsNullOrWhiteSpace(message)) message = "驱动状态未确认正常。";
        return message + (RebootRequired ? "；Windows 报告需要重新启动计算机。" : "");
    }
}

public sealed record DriverRecoveryProcessResult(int ExitCode, string StandardOutput = "", string StandardError = "");

/// <summary>Process execution is replaceable so diagnostics never need to load a real driver.</summary>
public interface IDriverRecoveryProcessBackend
{
    bool FileExists(string path);
    Task<DriverRecoveryProcessResult> RunAsync(ProcessStartInfo startInfo);
}

/// <summary>Only the installed, receipt-scoped status and ordinary PnP restart commands are exposed.</summary>
public sealed class DriverRecoveryClient(IDriverRecoveryProcessBackend? backend = null)
{
    private readonly IDriverRecoveryProcessBackend _backend = backend ?? new DriverRecoveryProcessBackend();
    public static string ReceiptPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Auralis", "driver-receipt.json");
    internal static string ChannelNamesPath => Path.Combine(Path.GetDirectoryName(ReceiptPath)!, "channel-names.json");
    public static string HelperPath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "helper", "Auralis.DeviceSetup.exe"));
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<DriverRecoveryStatus?> ReadStatusAsync()
    {
        // Application-only installations have no driver receipt and never request elevation.
        if (!_backend.FileExists(ReceiptPath)) return null;
        var result = await _backend.RunAsync(CreateCommand("driver-status", elevated: false));
        DriverRecoveryStatus? status = null;
        if (!string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            try { status = JsonSerializer.Deserialize<DriverRecoveryStatus>(result.StandardOutput, JsonOptions); }
            catch (JsonException error) { throw new InvalidOperationException($"读取驱动状态失败（退出码 {result.ExitCode}）：{result.StandardError.Trim()}；{error.Message}", error); }
        }
        // A helper may use a nonzero exit code to report unhealthy devices; retain its native details.
        if (status?.Devices is not null) return status;
        throw new InvalidOperationException($"读取驱动状态失败（退出码 {result.ExitCode}）：{(string.IsNullOrWhiteSpace(result.StandardError) ? "安装助手未返回设备状态。" : result.StandardError.Trim())}");
    }

    public async Task<int> RestartAsync() => (await _backend.RunAsync(CreateCommand("restart-driver", elevated: true))).ExitCode;

    public async Task<int> RestartWithCustomHooksAsync() => (await _backend.RunAsync(CreateHookCommand())).ExitCode;

    internal async Task<bool> HasPendingChannelNamesAsync()
    {
        // Older and application-only installations have no name journal and need no extra process.
        if (!_backend.FileExists(ReceiptPath) || !_backend.FileExists(ChannelNamesPath)) return false;
        var result = await _backend.RunAsync(CreateCommand("channel-names-status", elevated: false));
        try
        {
            using var document = JsonDocument.Parse(result.StandardOutput);
            if (result.ExitCode == 0 && document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("pending", out var pending) &&
                pending.ValueKind is JsonValueKind.True or JsonValueKind.False) return pending.GetBoolean();
        }
        catch (JsonException) { /* Report a failed journal read instead of assuming that names are safe. */ }
        throw new InvalidOperationException($"读取待恢复通道名称失败（退出码 {result.ExitCode}）。{result.StandardError.Trim()}");
    }

    internal async Task<int> RestoreChannelNamesAsync()
    {
        if (!_backend.FileExists(ReceiptPath) || !_backend.FileExists(HelperPath))
            throw new InvalidOperationException("缺少已安装的驱动助手或回执，请更新安装。");
        return (await _backend.RunAsync(CreateCommand("restore-channel-names", elevated: true))).ExitCode;
    }

    internal async Task<int> RenameChannelsAsync(string encodedNames, bool customHooks)
    {
        if (!_backend.FileExists(ReceiptPath) || !_backend.FileExists(HelperPath))
            throw new InvalidOperationException("缺少已安装的驱动助手或回执，请更新安装。");
        var start = customHooks ? CreateHookCommand() : CreateCommand("rename-channels", elevated: true);
        start.ArgumentList.Add(customHooks ? "-ChannelNames" : "--names");
        start.ArgumentList.Add(encodedNames);
        return (await _backend.RunAsync(start)).ExitCode;
    }

    private ProcessStartInfo CreateHookCommand()
    {
        string script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "custom-hooks", "Recover-Driver.ps1"));
        if (!_backend.FileExists(script)) throw new InvalidOperationException("自定义驱动恢复脚本缺失，请重新安装 Auralis。 ");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetDirectoryName(HelperPath)!
        };
        foreach (string arg in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script }) start.ArgumentList.Add(arg);
        return start;
    }

    private static ProcessStartInfo CreateCommand(string verb, bool elevated)
    {
        var start = new ProcessStartInfo(HelperPath)
        {
            UseShellExecute = elevated, Verb = elevated ? "runas" : "",
            WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = !elevated,
            RedirectStandardOutput = !elevated, RedirectStandardError = !elevated,
            WorkingDirectory = Path.GetDirectoryName(HelperPath)!
        };
        if (!elevated) { start.StandardOutputEncoding = Encoding.UTF8; start.StandardErrorEncoding = Encoding.UTF8; }
        start.ArgumentList.Add(verb); start.ArgumentList.Add("--receipt"); start.ArgumentList.Add(ReceiptPath);
        return start;
    }
}

internal sealed class DriverRecoveryProcessBackend : IDriverRecoveryProcessBackend
{
    public bool FileExists(string path) => File.Exists(path);
    public async Task<DriverRecoveryProcessResult> RunAsync(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Windows 未能启动驱动安装助手。");
        var output = startInfo.RedirectStandardOutput ? process.StandardOutput.ReadToEndAsync() : Task.FromResult("");
        var error = startInfo.RedirectStandardError ? process.StandardError.ReadToEndAsync() : Task.FromResult("");
        await process.WaitForExitAsync();
        return new(process.ExitCode, await output, await error);
    }
}
