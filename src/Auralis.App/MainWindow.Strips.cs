using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Auralis.Core;
using Auralis.App.Controls;

namespace Auralis.App;

public sealed partial class MainWindow
{
    private UIElement InputTools(InputChannel input, int index)
    {
        var id = input.Id; var contents = new StackPanel();
        var name = ChannelName(input.Name); contents.Children.Add(StripHeading(index, name));
        name.TextChanged += (_, _) => { if (_rebuilding) return; Input(id).Name = name.Text; _channelRefreshers[id](); HighlightPath(); ConfigurationChanged(); };
        _controlRefreshers.Add(() => name.Text = Input(id).Name);
        var choices = InputSourceChoices(input, index);
        var source = DevicePicker(choices, input.DeviceId); source.Margin = new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(source, $"{id} 输入设备");
        void RefreshSource()
        {
            var previous = _rebuilding; _rebuilding = true;
            try { choices = InputSourceChoices(Input(id), index); source.ItemsSource = choices; source.SelectedItem = choices.Single(option => option.Id == Input(id).DeviceId); }
            finally { _rebuilding = previous; }
        }
        _controlRefreshers.Add(RefreshSource);
        source.SelectionChanged += (_, _) =>
        {
            if (_rebuilding || source.SelectedItem is not DeviceOption option) return;
            var channel = Input(id); channel.DeviceId = option.Id;
            channel.ExpectedDeviceName = option.Id is null
                ? VirtualDeviceNaming.GetInputName(index + 1)
                : option.Id == "external" ? null : _devices.FirstOrDefault(device => device.Id == option.Id)?.Name;
            RefreshSource(); _channelRefreshers[id]();
            ConfigurationChanged();
        }; contents.Children.Add(source);
        var trimRow = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 0) };
        trimRow.Children.Add(Knob("声像", -1, 1, () => Input(id).Pan, value => Input(id).Pan = value, 0, "", "0.00"));
        trimRow.Children.Add(Knob("宽度", 0, 2, () => Input(id).Processing.StereoWidth, value => Input(id).Processing.StereoWidth = value, 1, "", "0.00"));
        var fx = new UniformGrid { Columns = 2 };
        foreach (var effect in _configuration.Effects) { var effectId = effect.Id; fx.Children.Add(Knob(effectId == "fx-1" ? "混响" : "延时", -60, 12, () => Input(id).EffectSends.GetValueOrDefault(effectId, -60), value => Input(id).EffectSends[effectId] = value, -60, "dB", "0")); }
        return ToolDock(contents, ProcessorAccess(id, () => Input(id).Processing), trimRow, fx, "效果发送");
    }

    private List<DeviceOption> InputSourceChoices(InputChannel input, int index)
    {
        int automaticInput = VirtualDeviceNaming.TryParse(input.ExpectedDeviceName, out var role, out int number) && role == VirtualDeviceRole.Input ? number : index + 1;
        var choices = new List<DeviceOption> { new(null, $"自动 / {VirtualDeviceNaming.GetInputName(automaticInput)}"), new("external", "播放器输入") };
        // Each strip already receives its virtual input through the automatic source.
        // Only physical capture devices belong in the alternate source picker.
        choices.AddRange(_devices.Where(device => device.IsCapture && !device.IsVirtual && !VirtualDeviceNaming.TryParse(device.Name, out _, out _)).Select(device => new DeviceOption(device.Id, device.Name)));
        AddMissingChoice(choices, input.DeviceId);
        return choices;
    }

    private UIElement OutputTools(OutputBus output)
    {
        var id = output.Id; var contents = new StackPanel(); var name = ChannelName(output.Name);
        contents.Children.Add(OutputBusHeading(output, name));
        name.TextChanged += (_, _) => { if (!_rebuilding) { Output(id).Name = name.Text; _channelRefreshers[id](); HighlightPath(); ConfigurationChanged(); } }; _controlRefreshers.Add(() => name.Text = Output(id).Name);
        bool virtualBus = OutputBusAddressing.IsVirtual(_configuration, output);
        var choices = virtualBus
            ? new List<DeviceOption> { new(null, $"自动：虚拟总线 {OutputBusAddressing.GetAddress(_configuration, output)[1..]}"), new("external", "ASIO 软件链路") }
            : new List<DeviceOption> { new(null, "内部总线（无设备）"), new("default", "系统默认输出"), new("external", "ASIO 软件链路") };
        choices.AddRange(_devices.Where(device => virtualBus
            ? device.IsCapture && OutputBusRouting.TryGetVirtualBusNumber(device, out _)
            : OutputBusRouting.IsHardwarePlaybackDevice(device)).Select(device => new DeviceOption(device.Id, VirtualDeviceNaming.GetDisplayName(device.Name))));
        AddMissingChoice(choices, output.DeviceId);
        var sink = DevicePicker(choices, output.DeviceId); sink.Margin = new Thickness(0); System.Windows.Automation.AutomationProperties.SetName(sink, $"{OutputBusAddressing.GetAddress(_configuration, output)} 输出设备"); contents.Children.Add(sink);
        var knobs = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 0) }; knobs.Children.Add(Knob("宽度", 0, 2, () => Output(id).Processing.StereoWidth, value => Output(id).Processing.StereoWidth = value, 1, "", "0.00")); knobs.Children.Add(Knob("延时", 0, 2000, () => Output(id).Processing.DelayMs, value => Output(id).Processing.DelayMs = value, 0, "ms", "0"));
        var returns = new UniformGrid { Columns = 2 };
        foreach (var effect in _configuration.Effects) { var effectId = effect.Id; returns.Children.Add(Knob(effectId == "fx-1" ? "混响" : "延时", -60, 12, () => Output(id).EffectReturns.GetValueOrDefault(effectId, -60), value => Output(id).EffectReturns[effectId] = value, 0, "dB", "0")); }
        var modeSection = new StackPanel();
        modeSection.Children.Add(ProcessorAccess(id, () => Output(id).Processing));
        var exclusive = new CheckBox { Content = "WASAPI 独占", IsChecked = output.Exclusive, FontSize = 12, Margin = new Thickness(0, 6, 0, 3), Tag = "strip", ToolTip = "WASAPI 独占适用于 A 硬件输出，可绕过 Windows 共享混音。B 虚拟总线及ASIO 软件链路无需此选项。更改后自动应用，音频可能短暂重连。" }; _topologyControls.Add(exclusive); _exclusiveControls[id] = exclusive;
        exclusive.Checked += (_, _) => { if (!_rebuilding) { Output(id).Exclusive = true; ConfigurationChanged(); } }; exclusive.Unchecked += (_, _) => { if (!_rebuilding) { Output(id).Exclusive = false; ConfigurationChanged(); } }; modeSection.Children.Add(exclusive);
        sink.SelectionChanged += (_, _) =>
        {
            if (_rebuilding || sink.SelectedItem is not DeviceOption option) return;
            var bus = Output(id);
            try
            {
                var device = _devices.FirstOrDefault(device => device.Id == option.Id);
                if (device is not null && VirtualDeviceNaming.TryParse(device.Name, out var role, out int number) && role == VirtualDeviceRole.Bus)
                    OutputBusAddressing.AssignAddress(_configuration, bus, $"B{number}");
                bus.DeviceId = option.Id;
                if (OutputBusAddressing.IsVirtual(_configuration, bus) || option.Id == "external") { bus.Exclusive = false; exclusive.IsChecked = false; }
                ConfigurationChanged();
            }
            catch (Exception ex) { ShowNotice(ex.Message, true); }
            Dispatcher.BeginInvoke(new Action(() => { if (_closing) return; RebuildMixer(); RefreshBusDependentWorkspaces(); }));
        };
        _controlRefreshers.Add(() =>
        {
            exclusive.IsChecked = Output(id).Exclusive;
            sink.SelectedItem = choices.FirstOrDefault(item => item.Id == Output(id).DeviceId);
        });
        return ToolDock(contents, modeSection, knobs, returns, "效果返回");
    }

    private static UIElement ToolDock(StackPanel endpoint, UIElement actions, UniformGrid controls, UniformGrid effects, string caption)
    {
        var dock = new Grid { Height = 166, Margin = new Thickness(10, 4, 10, 4) };
        dock.RowDefinitions.Add(new());
        dock.RowDefinitions.Add(new());
        var header = new DockPanel();
        if (actions is FrameworkElement group)
        {
            group.Width = 155;
            group.Margin = new Thickness(8, 0, 0, 0);
            group.VerticalAlignment = VerticalAlignment.Center;
        }
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        endpoint.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(endpoint);
        dock.Children.Add(header);
        var knobs = new DockPanel { LastChildFill = true, MaxWidth = 490 };
        var label = Studio.Label(caption[..2] + "\n" + caption[2..], 11, Muted);
        label.Margin = new Thickness(2);
        controls.Margin = new Thickness(0);
        var pair = new Grid();
        pair.ColumnDefinitions.Add(new());
        pair.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        pair.ColumnDefinitions.Add(new());
        pair.Children.Add(controls);
        Grid.SetColumn(label, 1);
        pair.Children.Add(label);
        Grid.SetColumn(effects, 2);
        pair.Children.Add(effects);
        knobs.Children.Add(pair);
        Grid.SetRow(knobs, 1);
        dock.Children.Add(knobs);
        return dock;
    }

    private static TextBox ChannelName(string text) => new()
    {
        Text = text, BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontWeight = FontWeights.SemiBold,
        Padding = new Thickness(1, 2, 0, 2), FontSize = 15, ToolTip = "单击编辑通道名称", VerticalContentAlignment = VerticalAlignment.Center
    };

    private static Border Badge(string label, Brush color)
    {
        var caption = Text(label, 12, color, FontWeights.Bold); caption.HorizontalAlignment = HorizontalAlignment.Center;
        return new Border { Child = caption, Background = new SolidColorBrush(((SolidColorBrush)color).Color) { Opacity = .12 },
            CornerRadius = new CornerRadius(5), MinWidth = 32, Padding = new Thickness(5, 4, 5, 4), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
    }

    private static UIElement StripHeading(int index, TextBox name)
    {
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 9), Height = 30 };
        heading.Children.Add(Badge($"{index + 1:00}", Teal)); heading.Children.Add(name); return heading;
    }

    private sealed record BusKindOption(bool IsVirtual, string Name) { public override string ToString() => Name; }
    private UIElement OutputBusHeading(OutputBus bus, TextBox name)
    {
        var id = bus.Id; var row = new StackPanel { Margin = new Thickness(0) };
        var address = Badge(OutputBusAddressing.GetAddress(_configuration, bus), OutputBusAddressing.IsVirtual(_configuration, bus) ? Studio.Violet : Amber);
        address.ToolTip = BusDescription(id); var title = new DockPanel { Height = 30 }; title.Children.Add(address); row.Children.Add(title);
        var choices = new[] { new BusKindOption(false, "A 硬件"), new BusKindOption(true, "B 虚拟") };
        var kind = new ComboBox { ItemsSource = choices, SelectedItem = choices.First(choice => choice.IsVirtual == OutputBusAddressing.IsVirtual(_configuration, bus)), MinHeight = 30, FontSize = 12, Width = 105, Margin = new Thickness(0, 0, 8, 0), Tag = "strip", Padding = new Thickness(10, 3, 2, 3), ToolTip = "A：发送到绑定的硬件播放设备。B：Bn 对应“虚拟总线 n”，供会议或录音应用接收。切换类别会清除旧设备绑定；ASIO 软件链路不创建 Windows 录音设备。更改后自动应用，音频可能短暂重连。" };
        kind.SelectionChanged += (_, _) =>
        {
            if (_rebuilding || kind.SelectedItem is not BusKindOption choice) return;
            try { OutputBusAddressing.AssignKind(_configuration, Output(id), choice.IsVirtual); ConfigurationChanged(); }
            catch (Exception ex) { ShowNotice(ex.Message, true); }
            Dispatcher.BeginInvoke(new Action(() => { if (_closing) return; RebuildMixer(); RefreshBusDependentWorkspaces(); }));
        };
        _topologyControls.Add(kind); title.Children.Add(kind); title.Children.Add(name); row.Margin = new Thickness(0, 0, 0, 8);
        return row;
    }
    private static TextBlock SectionLabel(string text) { var label = Text(text, 11, Muted, FontWeights.Medium); return label; }
    private UIElement ProcessorAccess(string id, Func<ChannelProcessing> get)
    {
        var grid = new UniformGrid { Columns = 2 };
        var effects = Studio.ActionButton("effects", "音效", "调节此通道的音效");
        var format = Studio.ActionButton("format", "格式", "设置此设备的采样率、位深、缓冲和工作模式");
        effects.Click += (_, _) => ShowChannelEffects(id); format.Click += (_, _) => ShowDeviceSettingsForChannel(id);
        effects.Margin = new Thickness(0, 0, 3, 0); format.Margin = new Thickness(3, 0, 0, 0);
        foreach (var button in new[] { effects, format })
        {
            button.Padding = new Thickness(2, 4, 2, 4); button.Foreground = Muted; button.BorderThickness = new Thickness(0); grid.Children.Add(button);
        }
        void Refresh()
        {
            var p = get();
            bool on = p.Equalizer.Enabled || p.Compressor.Enabled || p.Gate.Enabled || p.DeEsser.Enabled || p.NoiseReduction.Enabled ||
                p.Chorus.Enabled || p.Pitch.Enabled || p.Multiband.Enabled || p.Spatial.Enabled;
            effects.Foreground = on ? Teal : Muted; effects.Background = on ? Studio.Active : Studio.Raised;
        }
        Refresh(); _controlRefreshers.Add(Refresh); return grid;
    }
    private UIElement Knob(string label, double min, double max, Func<float> read, Action<float> write, double reset, string unit, string format)
    {
        var knob = new RotaryKnob { Minimum = min, Maximum = max, Value = read(), DefaultValue = reset, Label = label, Unit = unit, DisplayFormat = format, MaxWidth = 72, Height = 78, HorizontalAlignment = HorizontalAlignment.Center };
        knob.ValueChanged += (_, args) => { if (!_rebuilding) { write((float)args.NewValue); ConfigurationChanged(); } }; _controlRefreshers.Add(() => knob.Value = read()); return knob;
    }
    private string BusDescription(string id)
    {
        var output = Output(id); var address = OutputBusAddressing.GetAddress(_configuration, output);
        bool virtualBus = OutputBusAddressing.IsVirtual(_configuration, output);
        var destination = output.DeviceId switch { null when virtualBus => $"自动：虚拟总线 {address[1..]}（端点未连接时不可用）", null => "内部总线（无设备输出）", "external" => "ASIO 软件链路（非 Windows 录音设备）", "default" => "系统默认播放设备", _ => _devices.FirstOrDefault(device => device.Id == output.DeviceId) is { } device ? VirtualDeviceNaming.GetDisplayName(device.Name) : "设备未连接：" + output.DeviceId };
        var kind = virtualBus ? $"B：{address} 对应“虚拟总线 {address[1..]}”，供其他应用接收" : "A：硬件输出，发送到此总线绑定的播放设备";
        return $"{address} · {output.Name}\n{kind}\n目标：{destination}";
    }
}
