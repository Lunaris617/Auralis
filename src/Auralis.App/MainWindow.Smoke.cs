using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Auralis.App.Workspaces;
using Auralis.Core;

namespace Auralis.App;

public sealed partial class MainWindow
{
    private bool _busAddressChecksPassed;
    private bool _legacyBusMigrationChecksPassed;

    internal void ConfigureSmokeMixedBuses()
    {
        if (_configuration.Outputs.Count < 2) throw new InvalidOperationException("A/B 验证需要至少两条输出通道。");
        _configuration.Outputs[1].BusAddress = "B1";
        _configuration.Outputs[1].DeviceId = null;
        _configuration.Outputs[1].Exclusive = false;
        RebuildMixer();
        ShowNotice("预览模式 · A1 使用默认播放设备，B1 对应虚拟录音端。未启动音频引擎。");
    }

    private void VerifyBusAddressing()
    {
        var original = _configuration; var selection = _selectedId;
        var width = Width; var height = Height;
        var path = Path.Combine(Path.GetTempPath(), $"auralis-bus-smoke-{Guid.NewGuid():N}.json");
        try
        {
            VerifyLegacyBusMigration();
            _configuration = MixerConfiguration.CreateDefault(3, 3);
            _configuration.Outputs[1].BusAddress = "B1"; _configuration.Outputs[1].DeviceId = null; _configuration.Outputs[1].Exclusive = false;
            RebuildMixer(); VerifyStartup();
            VerifyBusLabels();
            foreach (var bus in _configuration.Outputs.Take(2))
            {
                var inputId = _configuration.Inputs[0].Id; var before = _configuration.Routes.Select(route => route.Enabled).ToArray();
                var route = Route(inputId, bus.Id); var oldValue = route.Enabled;
                var send = _sendToggles.First(item => item.Input == inputId && item.Output == bus.Id && Equals(item.Button.Content, OutputBusAddressing.GetAddress(_configuration, bus)));
                send.Button.IsChecked = !oldValue;
                if (route.Enabled == oldValue || _sendToggles.Where(item => item.Input == inputId && item.Output == bus.Id).Any(item => item.Button.IsChecked != route.Enabled))
                    throw new InvalidOperationException("A/B 发送未更新原路由及矩阵。");
                for (var index = 0; index < before.Length; index++) if (!ReferenceEquals(_configuration.Routes[index], route) && _configuration.Routes[index].Enabled != before[index])
                    throw new InvalidOperationException("发送 A/B 输出通道影响了其他路由。");
                send.Button.IsChecked = oldValue;
            }
            var addresses = _configuration.Outputs.Select(bus => (bus.Id, address: OutputBusAddressing.GetAddress(_configuration, bus))).ToArray();
            // This fixture verifies its explicit three-strip scene independently of host installation size.
            ProfileStore.Export(_configuration, path); var reloaded = ProfileStore.Import(path, 3, 3);
            if (!addresses.SequenceEqual(reloaded.Outputs.Select(bus => (bus.Id, OutputBusAddressing.GetAddress(reloaded, bus)))))
                throw new InvalidOperationException("A/B 地址在保存重载后发生改变。");
            var next = _configuration.Clone(); next.Outputs[1].BusAddress = "B2";
            if (!SameUiTopology(_configuration, next)) throw new InvalidOperationException("地址变化被错误视为音频设备变化。");
            ApplyExternalConfiguration(next); VerifyBusLabels();
            _configuration = MixerConfiguration.CreateDefault(3, 10); RebuildMixer();
            var retired = _sendToggles.Last().Button;
            ApplyExternalConfiguration(MixerConfiguration.CreateDefault(3, 3));
            retired.IsChecked = !retired.IsChecked;
            VerifyStartup();
            _busAddressChecksPassed = true;
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            _configuration = original; _selectedId = selection;
            RebuildMixer(); RefreshBusDependentWorkspaces(); Width = width; Height = height; ArrangeSmokeSurface();
        }
    }

    private void VerifyLegacyBusMigration()
    {
        var devices = _devices;
        try
        {
            _devices =
            [
                new AudioDeviceInfo("smoke-known-virtual-render", "Auralis Bus 02", false, true, 48000, 2, false),
                new AudioDeviceInfo("smoke-current-virtual-capture", VirtualDeviceNaming.GetBusName(2), true, true, 48000, 2, false)
            ];
            var legacy = MixerConfiguration.CreateDefault(3, 3); foreach (var bus in legacy.Outputs) bus.BusAddress = null;
            legacy.Outputs[0].DeviceId = "external"; legacy.Outputs[1].DeviceId = _devices[0].Id; legacy.Outputs[2].DeviceId = "smoke-disconnected";
            NormalizeLegacyBusAddresses(legacy);
            if (!legacy.Outputs.Select(bus => OutputBusAddressing.GetAddress(legacy, bus)).SequenceEqual(new[] { "B1", "B2", "A3" }) || !legacy.Outputs.Select(bus => bus.Id).SequenceEqual(new[] { "out-1", "out-2", "out-3" }))
                throw new InvalidOperationException("多个旧虚拟输出迁移时漏分配或改变了路由 ID。");
            if (legacy.Outputs[0].Exclusive || legacy.Outputs[1].Exclusive) throw new InvalidOperationException("旧虚拟输出迁移后没有切换为共享模式。");
            if (legacy.Outputs[1].DeviceId != "smoke-current-virtual-capture")
                throw new InvalidOperationException("旧 Bus 播放端点没有迁移到同编号录音端点。");
            legacy.Outputs[0].BusAddress = "A7"; legacy.Outputs[1].BusAddress = "B4"; legacy.Outputs[2].BusAddress = null;
            NormalizeLegacyBusAddresses(legacy);
            if (legacy.Outputs[0].BusAddress != "A7" || legacy.Outputs[1].BusAddress != "B4" || legacy.Outputs[2].BusAddress is not null)
                throw new InvalidOperationException("迁移覆盖了显式类别或未知离线设备。");
            _legacyBusMigrationChecksPassed = true;
        }
        finally { _devices = devices; }
    }

    private void VerifyBusLabels()
    {
        foreach (var bus in _configuration.Outputs)
        {
            var address = OutputBusAddressing.GetAddress(_configuration, bus);
            if (!Descendants<TextBlock>(_stripBorders[bus.Id]).Any(label => label.Text == address))
                throw new InvalidOperationException("输出条地址与路由不一致。");
            if (_sendToggles.Where(item => item.Output == bus.Id).Any(item => !Equals(item.Button.Content, address)))
                throw new InvalidOperationException("发送按钮地址与路由不一致。");
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
}
