using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Auralis.App.Controls;
using Auralis.Core;

namespace Auralis.App;

public sealed partial class MainWindow
{
    private const double InputWidth = 114, OutputWidth = 106, BankGap = 12;
    private readonly UniformGrid _sources = new();
    private readonly UniformGrid _sinks = new();
    private readonly TextBlock _inputLegend = Studio.Label("", 14, Teal, true);
    private readonly TextBlock _outputLegend = Studio.Label("", 14, Amber, true);
    private readonly TextBlock _sendHint = Studio.Label("点击编号发送  ·  右键调节增益", 11, Muted);

    private void BuildSignalBoard()
    {
        var inputs = _configuration.Inputs;
        var outputs = _configuration.Outputs;
        _stripHost.RowDefinitions.Clear();
        _stripHost.ColumnDefinitions.Clear();
        _stripHost.ColumnDefinitions.Add(new());
        _stripHost.ColumnDefinitions.Add(new() { Width = new GridLength(BankGap) });
        _stripHost.ColumnDefinitions.Add(new());
        _stripHost.RowDefinitions.Add(new() { Height = new GridLength(34) });
        _stripHost.RowDefinitions.Add(new() { Height = new GridLength(148) });
        _stripHost.RowDefinitions.Add(new() { Height = new GridLength(34) });
        _stripHost.RowDefinitions.Add(new());
        _sources.Children.Clear();
        _sinks.Children.Clear();
        _inputLegend.Text = $"输入通道    {inputs.Count:00}";
        _outputLegend.Text = $"输出母线    {outputs.Count:00}";
        _inputLegend.Margin = _outputLegend.Margin = new Thickness(8, 0, 0, 0);
        _sendHint.HorizontalAlignment = HorizontalAlignment.Right;
        _sendHint.Margin = new Thickness(0, 0, 8, 0);
        Place(_inputLegend, 0, 0);
        Place(_sendHint, 0, 0);
        Place(_sources, 0, 1, 3);
        _channelTools.BorderBrush = Line;
        _channelTools.BorderThickness = new Thickness(1);
        _channelTools.Background = Studio.Surface;
        Place(_channelTools, 2, 0, 2);
        Place(_outputLegend, 2, 2);
        Place(_sinks, 2, 3);
        void Place(FrameworkElement element, int column, int row, int span = 1)
        {
            Grid.SetColumn(element, column);
            Grid.SetRow(element, row);
            Grid.SetRowSpan(element, span);
            _stripHost.Children.Add(element);
        }
        for (int index = 0; index < inputs.Count; index++)
            _sources.Children.Add(ChannelStrip(inputs[index].Id, $"{index + 1:00}", Teal, true));
        foreach (var bus in outputs)
        {
            var address = OutputBusAddressing.GetAddress(_configuration, bus);
            var accent = OutputBusAddressing.IsVirtual(_configuration, bus) ? Studio.Violet : Amber;
            _sinks.Children.Add(ChannelStrip(bus.Id, address, accent, false));
        }
        _pathLabel.TextTrimming = TextTrimming.CharacterEllipsis;
    }

    private Border ChannelStrip(string id, string code, Brush accent, bool source)
    {
        _accents[id] = accent;
        var body = new DockPanel { Margin = new Thickness(4, 3, 4, 4) };
        var heading = new DockPanel { Height = 27 };
        DockPanel.SetDock(heading, Dock.Top);
        var badge = Badge(code, accent);
        badge.Padding = new Thickness(2);
        badge.MinWidth = 24;
        badge.Margin = new Thickness(0, 0, 4, 0);
        heading.Children.Add(badge);
        var title = Studio.Label("", 12, strong: true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.Children.Add(title);
        body.Children.Add(heading);

        var device = Studio.Label("", 11, Muted);
        device.TextTrimming = TextTrimming.CharacterEllipsis;
        device.Margin = new Thickness(5, 0, 5, 3);
        DockPanel.SetDock(device, Dock.Top);
        body.Children.Add(device);
        UniformGrid? sends = null;
        if (source)
        {
            sends = new UniformGrid { Height = 50 };
            foreach (var bus in _configuration.Outputs) sends.Children.Add(SendPoint(id, bus.Id));
            DockPanel.SetDock(sends, Dock.Bottom);
            body.Children.Add(sends);
        }

        var mute = new ToggleButton { Tag = "mute", Content = "静音", ToolTip = "静音" };
        var alt = new ToggleButton { Tag = source ? "solo" : "limit", Content = source ? "独奏" : "保护", ToolTip = source ? "独奏" : "峰值保护" };
        var switches = new UniformGrid { Margin = new Thickness(0, 2, 0, 2) };
        foreach (var button in new[] { mute, alt })
        {
            button.MinHeight = 22;
            button.Padding = new Thickness(0);
            button.Margin = new Thickness(1);
            AutomationProperties.SetName(button, $"{code} {button.ToolTip}");
            switches.Children.Add(button);
        }
        // Keep the mute row full width when the sends form a side column.
        body.Children.Insert(2, switches);

        var levels = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        levels.ColumnDefinitions.Add(new());
        levels.ColumnDefinitions.Add(new() { Width = new GridLength(.5, GridUnitType.Star) });
        var fader = new ConsoleFader { Accent = accent };
        AutomationProperties.SetName(fader, $"{code} 增益 dB");
        var meter = new LedMeter();
        AutomationProperties.SetName(meter, $"{code} 左右声道峰值 dBFS");
        _meters[id] = meter;
        Grid.SetColumn(meter, 1);
        levels.Children.Add(fader);
        levels.Children.Add(meter);
        body.Children.Add(levels);

        var border = new Border
        {
            Child = body, Background = Studio.Surface, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3), Margin = new Thickness(1, 2, 1, 2)
        };
        _stripBorders[id] = border;
        void ArrangeStrip(double width, double height)
        {
            bool side = source && width >= 138 && height >= 258;
            bool caption = width >= 130 && height >= 216;
            title.FontSize = width >= 160 ? 14 : width < 112 ? 11 : 12;
            device.Visibility = caption ? Visibility.Visible : Visibility.Collapsed;
            switches.Columns = 2;
            switches.Height = height >= 335 ? 40 : 28;
            DockPanel.SetDock(switches, Dock.Bottom);
            double space = width - 12;
            if (sends != null)
            {
                int count = sends.Children.Count;
                if (side)
                {
                    double available = height - switches.Height - 60;
                    int columns = count * 26 <= available ? 1 : 2;
                    sends.Columns = columns;
                    sends.Width = Math.Min(Math.Min(54 * columns, width * .29), space - 85);
                    sends.Height = Math.Min(available, Math.Ceiling((double)count / columns) * 38);
                    sends.VerticalAlignment = VerticalAlignment.Center;
                    space -= sends.Width;
                    DockPanel.SetDock(sends, Dock.Right);
                }
                else
                {
                    sends.Columns = count <= 5 ? count : (count + 1) / 2;
                    sends.Width = double.NaN;
                    sends.Height = count <= 5 ? 31 : height >= 270 ? 62 : 50;
                    DockPanel.SetDock(sends, Dock.Bottom);
                }
                foreach (ToggleButton point in sends.Children)
                    point.FontSize = (side ? sends.Width : space) / sends.Columns >= 28 ? 13 : 10.5;
            }
            levels.Width = Math.Min(133, space);
        }
        ArrangeStrip(InputWidth - 4, 200);
        border.SizeChanged += (_, args) => ArrangeStrip(args.NewSize.Width, args.NewSize.Height);
        border.PreviewMouseLeftButtonDown += (_, _) => SelectChannel(id);
        border.GotKeyboardFocus += (_, _) => SelectChannel(id);
        _channelRefreshers[id] = () =>
        {
            title.Text = source ? Input(id).Name : Output(id).Name;
            if (!source && title.Text.StartsWith("输出总线 ", StringComparison.Ordinal))
                title.Text = title.Text[2..];
            var endpoint = source ? Input(id).DeviceId : Output(id).DeviceId;
            device.Text = endpoint switch
            {
                null when source => $"自动 · {Input(id).ExpectedDeviceName ?? VirtualDeviceNaming.GetInputName(int.Parse(code))}",
                null when code.StartsWith('B') => $"虚拟总线 {code[1..]}",
                null => "内部总线",
                "external" => source ? "播放器" : "ASIO",
                "default" => "默认播放设备",
                _ => _devices.FirstOrDefault(d => d.Id == endpoint)?.Name ?? "设备未连接"
            };
            heading.ToolTip = source ? $"{title.Text} · {device.Text}" : BusDescription(id);
            fader.Value = source ? Input(id).GainDb : Output(id).GainDb;
            mute.IsChecked = source ? Input(id).Muted : Output(id).Muted;
            alt.IsChecked = source ? Input(id).Solo : Output(id).Limiter;
        };
        _channelRefreshers[id]();
        fader.ValueChanged += (_, e) =>
        {
            if (_rebuilding) return;
            if (source) Input(id).GainDb = (float)e.NewValue;
            else Output(id).GainDb = (float)e.NewValue;
            ConfigurationChanged();
        };
        void Change(object sender, RoutedEventArgs e)
        {
            if (_rebuilding) return;
            var value = ((ToggleButton)sender).IsChecked == true;
            if (sender == mute)
            {
                if (source) Input(id).Muted = value;
                else Output(id).Muted = value;
            }
            else if (source) Input(id).Solo = value;
            else Output(id).Limiter = value;
            ConfigurationChanged();
        }
        mute.Checked += Change;
        mute.Unchecked += Change;
        alt.Checked += Change;
        alt.Unchecked += Change;
        return border;
    }

    private ToggleButton SendPoint(string input, string output)
    {
        var address = OutputBusAddressing.GetAddress(_configuration, Output(output));
        var point = new ToggleButton
        {
            Tag = address.StartsWith('B') ? "virtual" : "hardware",
            Content = address, FontFamily = new FontFamily("Consolas"), FontSize = 10.5,
            IsChecked = Route(input, output).Enabled, Margin = new Thickness(1),
            Padding = new Thickness(0), MinHeight = 21,
            ToolTip = "切换发送，右键调节发送增益"
        };
        AutomationProperties.SetName(point, $"{Input(input).Name} 发送到 {address}");
        point.ToolTipOpening += (_, _) => point.ToolTip =
            $"{Input(input).Name} → {BusDescription(output)}\n发送增益 {GainText(Route(input, output).GainDb)} · 右键调节";
        point.MouseEnter += (_, _) => HighlightPath(input, output);
        point.MouseLeave += (_, _) => HighlightPath();
        point.GotKeyboardFocus += (_, _) => HighlightPath(input, output);
        point.LostKeyboardFocus += (_, _) => HighlightPath();
        void Change(object sender, RoutedEventArgs args)
        {
            if (_rebuilding) return;
            var target = _configuration.Routes.FirstOrDefault(r => r.InputId == input && r.OutputId == output);
            if (target is null) return;
            target.Enabled = point.IsChecked == true;
            if (point.IsMouseOver || point.IsKeyboardFocused) HighlightPath(input, output);
            else HighlightPath();
            ConfigurationChanged();
        }
        point.Checked += Change;
        point.Unchecked += Change;
        point.ContextMenuOpening += (_, e) =>
        {
            e.Handled = true;
            var target = Route(input, output);
            var menu = new ContextMenu { PlacementTarget = point, Placement = PlacementMode.Bottom };
            var label = Studio.Label("", 13, Studio.Ink, true);
            void Caption() => label.Text = $"{Input(input).Name} → {address}    {GainText(target.GainDb)}";
            Caption();
            var gain = new ConsoleFader { Width = 85, Height = 190, Value = target.GainDb, Accent = _accents[output] };
            gain.ValueChanged += (_, change) =>
            {
                if (!_configuration.Routes.Contains(target)) return;
                target.GainDb = (float)change.NewValue;
                Caption();
                ConfigurationChanged();
            };
            var panel = new StackPanel();
            panel.Children.Add(label);
            panel.Children.Add(gain);
            menu.Items.Add(new MenuItem { Header = panel, StaysOpenOnClick = true });
            menu.IsOpen = true;
        };
        // A non-null menu enables WPF's keyboard and mouse ContextMenuOpening event.
        point.ContextMenu = _sendMenu;
        _sendToggles.Add((point, input, output));
        return point;
    }

    private readonly ContextMenu _sendMenu = new();

    private void HighlightPath(string? input = null, string? output = null)
    {
        if (!_stripBorders.ContainsKey(_selectedId) ||
            (input != null && !_stripBorders.ContainsKey(input)) ||
            (output != null && !_stripBorders.ContainsKey(output))) return;
        var preview = input != null && output != null;
        var linked = new HashSet<string>();
        var count = 0;
        foreach (var send in _sendToggles)
        {
            bool active = send.Button.IsChecked == true;
            if (active) count++;
            var relevant = preview ? send.Input == input && send.Output == output
                : send.Input == _selectedId || send.Output == _selectedId;
            if (active && relevant)
                linked.Add(send.Input == _selectedId ? send.Output : send.Input);
            send.Button.Opacity = relevant || active ? 1 : .76;
        }
        foreach (var (key, strip) in _stripBorders)
        {
            bool selected = preview ? key == input || key == output : key == _selectedId;
            strip.BorderBrush = selected || (!preview && linked.Contains(key)) ? _accents[key] : Line;
            strip.Background = selected ? Studio.Raised : Studio.Surface;
        }
        string Address(string id) => OutputBusAddressing.GetAddress(_configuration, Output(id));
        string Paths(IEnumerable<string> names) => linked.Count == 0 ? "未连接" : string.Join("  ·  ", names);
        if (preview)
        {
            var route = Route(input!, output!);
            _pathLabel.Text = $"{Input(input!).Name}   →   {Address(output!)}  {Output(output!).Name}     {(route.Enabled ? GainText(route.GainDb) : "未连接")}";
        }
        else if (_configuration.Inputs.Any(i => i.Id == _selectedId))
            _pathLabel.Text = $"{Input(_selectedId).Name}   →   {Paths(linked.Select(Address))}";
        else
            _pathLabel.Text = $"{Address(_selectedId)}  {Output(_selectedId).Name}   ←   {Paths(linked.Select(id => Input(id).Name))}";
        _pathLabel.ToolTip = _pathLabel.Text;
        _routeCount.Text = $"已连接  {count} / {_sendToggles.Count}";
    }

    private void RefreshLevels(EngineStatus status)
    {
        if (!status.IsRunning)
        {
            foreach (var meter in _meters.Values) meter.Clear();
            return;
        }
        foreach (var reading in status.Inputs.Concat(status.Outputs))
            if (_meters.TryGetValue(reading.Id, out var meter))
                meter.Update(reading.PeakLeft, reading.PeakRight, reading.Rms);
    }
}
