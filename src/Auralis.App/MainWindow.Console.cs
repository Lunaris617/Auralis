using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Auralis.Core;
using Auralis.App.Controls;

namespace Auralis.App;

public sealed partial class MainWindow
{
    private readonly ContentControl _workspace = new();
    private readonly ContentControl _inspectorHost = new();
    private readonly List<Action> _controlRefreshers = [];
    private readonly Dictionary<string, Border> _stripBorders = [];
    private readonly List<(ToggleButton Button, string Input, string Output)> _sendToggles = [];
    private readonly List<(Button Button, string Key)> _navigation = [];
    private readonly TextBlock _formatReadout = Text("48 kHz   ·   2 ch", 12, Muted, FontWeights.SemiBold);
    private TextBlock? _bufferLabel;
    private UIElement? _consoleWorkspace;
    private ScrollViewer? _stripScroll;
    private readonly Grid _stripHost = new();
    private readonly TextBlock _pathLabel = Studio.Label("", 13, Studio.Ink, true);
    private readonly TextBlock _routeCount = Mono("", 13, Teal);
    private readonly Dictionary<string, Action> _channelRefreshers = [];
    private readonly Dictionary<string, Brush> _accents = [];
    private string _selectedId = "in-1";
    private static readonly Brush Line = Studio.Edge;
    private const double RailWidth = 76;

    private UIElement BuildLayout()
    {
        var root = new Grid { Background = Studio.Canvas };
        foreach (var height in new[] { new GridLength(CaptionHeight), new GridLength(50), new GridLength(1, GridUnitType.Star), new GridLength(30) })
            root.RowDefinitions.Add(new RowDefinition { Height = height });
        root.Children.Add(BuildTitleBar());
        var transport = BuildTransport(); Grid.SetRow(transport, 1); root.Children.Add(transport);
        var main = new Grid(); main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(RailWidth) }); main.ColumnDefinitions.Add(new ColumnDefinition());
        var rail = new StackPanel { Margin = new Thickness(6, 8, 6, 8) };
        AddNavigation(rail, "console", "混音台");
        AddNavigation(rail, "topology", "拓扑");
        AddFunctionalNavigation(rail); AddNavigation(rail, "devices", "设备"); AddNavigation(rail, "settings", "设置");
        var railScroll = Scroll(rail); railScroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        main.Children.Add(new Border { Background = Studio.Rail, Child = railScroll, BorderThickness = new Thickness(0, 0, 1, 0), BorderBrush = Line });
        _workspace.HorizontalContentAlignment = HorizontalAlignment.Stretch; _workspace.VerticalContentAlignment = VerticalAlignment.Stretch;
        Grid.SetColumn(_workspace, 1); main.Children.Add(_workspace); Grid.SetRow(main, 2); root.Children.Add(main);
        _consoleWorkspace = BuildConsoleWorkspace(); _workspace.Content = _consoleWorkspace;

        var status = new DockPanel { Margin = new Thickness(16, 0, 16, 0) };
        _driverState.FontSize = 12; _driverState.TextTrimming = TextTrimming.CharacterEllipsis; _driverState.MaxWidth = 185;
        _driverState.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = _driverState });
        DockPanel.SetDock(_driverState, Dock.Left); status.Children.Add(_driverState);
        _stats.Margin = new Thickness(12, 0, 0, 0); _stats.ToolTip = "估算值只包含设备缓冲时长，未计入通道延时、变调和前视限幅。";
        DockPanel.SetDock(_stats, Dock.Right); status.Children.Add(_stats);
        _notice.Margin = new Thickness(18, 0, 0, 0); _notice.TextTrimming = TextTrimming.CharacterEllipsis;
        _notice.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = _notice }); status.Children.Add(_notice);
        var footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Line, Background = Studio.Rail, Child = status };
        Grid.SetRow(footer, 3); root.Children.Add(footer); return root;
    }

    private UIElement BuildTransport()
    {
        var bar = new DockPanel { LastChildFill = true };
        _startButton.Content = Studio.SymbolLabel("restart", "重启引擎");
        _startButton.ToolTip = "重新连接音频设备。关闭窗口后引擎继续在托盘运行。";
        _startButton.Margin = new Thickness(0, 0, 14, 0); _startButton.VerticalAlignment = VerticalAlignment.Center;
        _startButton.Click += async (_, _) => await RestartEngineAsync();
        System.Windows.Automation.AutomationProperties.SetName(_startButton, "重启引擎");
        _stopButton.Visibility = Visibility.Collapsed; bar.Children.Add(_startButton);
        var format = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _bufferLabel = Text("引擎缓冲", 12, Muted); _bufferLabel.Margin = new Thickness(0, 0, 10, 0); format.Children.Add(_bufferLabel);
        _bufferChoice.Width = 184;
        _bufferChoice.SelectionChanged += (_, _) => { if (!_rebuilding && _bufferChoice.SelectedItem is BufferOption item) SetEngineBlockSize(item.Frames); };
        _topologyControls.Add(_bufferChoice);
        _bufferChoice.ToolTip = "Engine Buffer Size · 每次处理的采样数。时长按混音采样率计算，设备和 ASIO 缓冲分别设置。";
        System.Windows.Automation.AutomationProperties.SetName(_bufferChoice, "Engine Buffer Size");
        _bufferLabel.ToolTip = _bufferChoice.ToolTip; format.Children.Add(_bufferChoice);
        _formatReadout.Margin = new Thickness(16, 0, 0, 0); _formatReadout.ToolTip = "混音采样率和各输出通道的声道数。设备页可单独设置传输格式。";
        format.Children.Add(_formatReadout); format.Children.Add(Studio.Divider(true));
        _refreshButton.Content = Studio.Icon("refresh"); _refreshButton.Padding = new Thickness(6); _refreshButton.Width = 42; _refreshButton.ToolTip = "刷新设备";
        _refreshButton.Background = Brushes.Transparent; _refreshButton.BorderThickness = new Thickness(0); _refreshButton.Foreground = Muted;
        System.Windows.Automation.AutomationProperties.SetName(_refreshButton, "刷新设备");
        _refreshButton.Click += (_, _) => { RefreshDevices(); RebuildMixer(); RefreshDeviceSettingsFromConfiguration(); }; format.Children.Add(_refreshButton);
        DockPanel.SetDock(format, Dock.Right); bar.Children.Add(format);
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = _status });
        bar.Children.Add(BuildDriverRecoveryStatus());
        return new Border { Background = Panel, BorderBrush = Line, BorderThickness = new Thickness(0, 1, 0, 1), Padding = new Thickness(14, 7, 12, 7), Child = bar };
    }

    private UIElement BuildConsoleWorkspace()
    {
        var console = new Grid { Margin = new Thickness(14, 0, 14, 12) };
        console.RowDefinitions.Add(new() { Height = new GridLength(57) });
        console.RowDefinitions.Add(new());
        var header = new DockPanel { Margin = new Thickness(1, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        var pages = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var page in new[] { _inputPage, _outputPage })
        {
            page.BorderThickness = new Thickness(0);
            page.FontSize = 14;
            page.FontWeight = FontWeights.SemiBold;
            page.Width = 134;
            page.Height = 35;
            page.Click += (_, _) => SelectMixerPage(page == _outputPage);
            pages.Children.Add(page);
        }
        header.Children.Add(new Border { Background = Studio.Inset, Padding = new Thickness(3), CornerRadius = new CornerRadius(9), Child = pages });
        var routes = Studio.ActionButton("topology", "查看拓扑", "查看所有输入与输出之间的连接");
        routes.Click += (_, _) => SwitchWorkspace("topology");
        routes.Margin = new Thickness(14, 0, 0, 0);
        DockPanel.SetDock(routes, Dock.Right);
        header.Children.Add(routes);
        _routeCount.HorizontalAlignment = HorizontalAlignment.Right;
        header.Children.Add(_routeCount);
        console.Children.Add(header);

        _stripScroll = Scroll(_stripHost);
        _stripScroll.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _stripScroll.VerticalContentAlignment = VerticalAlignment.Stretch;
        _stripScroll.PanningMode = PanningMode.Both;
        _stripScroll.ScrollChanged += (_, e) =>
        {
            if (e.ViewportWidthChange != 0 || e.ViewportHeightChange != 0) UpdateStripWidths();
        };
        Grid.SetRow(_stripScroll, 1);
        console.Children.Add(_stripScroll);
        return console;
    }

    private void AddNavigation(Panel rail, string key, string caption)
    {
        var glyph = new StackPanel();
        glyph.Children.Add(Studio.Icon(key, 21));
        glyph.Children.Add(new TextBlock { Text = caption, Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Center });
        var button = new Button
        {
            Content = glyph, Padding = new Thickness(0), FontSize = 12, Height = 61, Margin = new Thickness(0, 2, 0, 2),
            BorderThickness = new Thickness(0), Background = key == "console" ? Studio.Active : Brushes.Transparent,
            Foreground = key == "console" ? Teal : Muted, ToolTip = caption
        };
        System.Windows.Automation.AutomationProperties.SetName(button, caption);
        button.Click += (_, _) => SwitchWorkspace(key); _navigation.Add((button, key)); rail.Children.Add(button);
    }

    private void SwitchWorkspace(string key)
    {
        if (key == "console") { _workspace.Content = _consoleWorkspace; RefreshConsoleControls(); UpdateStripWidths(); if (_presenting) RefreshLevels(_engine.GetStatus()); }
        else if (key == "topology") _workspace.Content = BuildTopology();
        else if (key == "settings") _workspace.Content = BuildSettingsWorkspace();
        else if (key == "devices") _workspace.Content = BuildDeviceWorkspace();
        else if (!SwitchFunctionalWorkspace(key)) return;
        UpdateWorkspacePolling();
        Studio.Reveal(_workspace);
        foreach (var nav in _navigation)
        {
            nav.Button.Background = nav.Key == key ? Studio.Active : Brushes.Transparent;
            nav.Button.Foreground = nav.Key == key ? Teal : Muted;
        }
    }

    private void RefreshDevices(bool allowWhileBusy = false)
    {
        if (_closing || ((_busy || _driverRecoveryInProgress) && !allowWhileBusy)) return;
        try
        {
            _devices = _engine.EnumerateDevices();
            int inputs = _devices.Count(device => !device.IsCapture && VirtualDeviceNaming.TryParse(device.IdentityName, out var role, out _) && role == VirtualDeviceRole.Input);
            int buses = _devices.Count(device => device.IsCapture && OutputBusRouting.TryGetVirtualBusNumber(device, out _));
            bool available = inputs > 0 || buses > 0;
            _driverState.Text = available ? $"●  驱动  {inputs} 输入 / {buses} 输出" : "●  虚拟驱动未连接";
            _driverState.Foreground = inputs > 0 && buses > 0 ? Teal : Amber;
            if (!available) ShowNotice("未检测到 Auralis 虚拟音频端点。可选择现有录音设备验证混音；虚拟输入和输出需要安装 Auralis 虚拟声卡驱动。", true);
        }
        catch (Exception ex) { _devices = []; _driverState.Text = "●  无法读取音频设备"; _driverState.Foreground = Amber; ShowNotice(ex.Message, true); }
    }

    private void RebuildMixer()
    {
        var previous = _rebuilding; _rebuilding = true;
        try
        {
            NormalizeLegacyBusAddresses(_configuration);
            EnsureRoutes();
            if (_consoleWorkspace is null) return;
            _topologyControls.RemoveAll(control => Equals(control.Tag, "strip"));
            _exclusiveControls.Clear();
            if (_pathLabel.Parent is Panel summary) summary.Children.Clear();
            _stripHost.Children.Clear();
            _meters.Clear();
            _controlRefreshers.Clear();
            _channelRefreshers.Clear();
            _stripBorders.Clear();
            _sendToggles.Clear();
            _accents.Clear();
            BuildSignalBoard();
            if (!_stripBorders.ContainsKey(_selectedId)) _selectedId = _showOutputs ? _configuration.Outputs[0].Id : _configuration.Inputs[0].Id;
            if (_workspace.Content is FrameworkElement { Tag: "topology" }) _workspace.Content = BuildTopology();
            RefreshEffectsWorkspace();
            UpdateSelection();
            UpdateStripWidths();
            _formatReadout.Text = $"{_configuration.SampleRate / 1000.0:0.###} kHz   ·   {_configuration.ChannelsPerStrip} ch";
            _bufferChoice.ItemsSource = MixerConfiguration.SupportedBlockSizes.Select(frames => new BufferOption(frames, _configuration.SampleRate)).ToArray();
            SyncEngineBlockSize();
        } finally { _rebuilding = previous; UpdateActions(); }
    }

    private void SetEngineBlockSize(int frames)
    {
        if (frames == _configuration.BlockSize) return;
        _configuration.BlockSize = frames;
        SyncEngineBlockSize();
        ConfigurationChanged();
    }

    private void SyncEngineBlockSize()
    {
        _bufferChoice.SelectedItem = _bufferChoice.Items.OfType<BufferOption>().First(item => item.Frames == _configuration.BlockSize);
        if (_masterBlockChoice is not null) SelectSetting(_masterBlockChoice, _configuration.BlockSize);
    }

    private void SelectChannel(string id)
    {
        if (_selectedId == id) return;
        _selectedId = id;
        UpdateSelection();
    }

    internal void SelectConsoleBankForSmoke(string bank)
    {
        if (bank is not ("inputs" or "outputs")) throw new ArgumentException("控制台 bank 必须是 inputs 或 outputs。");
        SwitchWorkspace("console");
        SelectChannel(bank == "outputs" ? _configuration.Outputs[0].Id : _configuration.Inputs[0].Id);
    }

    private void UpdateSelection()
    {
        int index = _configuration.Inputs.FindIndex(i => i.Id == _selectedId);
        ShowMixerBank(index < 0);
        UpdateActions();
        HighlightPath();
    }

    private void EnsureRoutes() { foreach (var input in _configuration.Inputs) foreach (var output in _configuration.Outputs) if (!_configuration.Routes.Any(route => route.InputId == input.Id && route.OutputId == output.Id)) _configuration.Routes.Add(new AudioRoute { InputId = input.Id, OutputId = output.Id }); }
    private InputChannel Input(string id) => _configuration.Inputs.First(input => input.Id == id);
    private OutputBus Output(string id) => _configuration.Outputs.First(output => output.Id == id);
    private AudioRoute Route(string input, string output) => _configuration.Routes.First(route => route.InputId == input && route.OutputId == output);
    private void SynchronizeSends() { var previous = _rebuilding; _rebuilding = true; try { foreach (var item in _sendToggles) item.Button.IsChecked = Route(item.Input, item.Output).Enabled; } finally { _rebuilding = previous; } foreach (var refresh in _channelRefreshers.Values) refresh(); HighlightPath(); }
    private void ApplyExternalConfiguration(MixerConfiguration configuration)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => ApplyExternalConfiguration(configuration)); return; }
        configuration.Validate(); NormalizeLegacyBusAddresses(configuration);
        bool topologyChanged = !SameUiTopology(_configuration, configuration);
        bool addressesChanged = !_configuration.Outputs.Select(bus => (bus.Id, OutputBusAddressing.GetAddress(_configuration, bus))).SequenceEqual(configuration.Outputs.Select(bus => (bus.Id, OutputBusAddressing.GetAddress(configuration, bus))));

        foreach (var item in configuration.Inputs) { var old = _configuration.Inputs.FirstOrDefault(input => input.Id == item.Id); if (old is not null && JsonSerializer.Serialize(old.Processing) == JsonSerializer.Serialize(item.Processing)) item.Processing = old.Processing; }
        foreach (var item in configuration.Outputs)
        {
            var old = _configuration.Outputs.FirstOrDefault(output => output.Id == item.Id);
            if (old is not null && JsonSerializer.Serialize(old.Processing) == JsonSerializer.Serialize(item.Processing)) item.Processing = old.Processing;
            if (old is not null && JsonSerializer.Serialize(old.PeakLimiter) == JsonSerializer.Serialize(item.PeakLimiter)) item.PeakLimiter = old.PeakLimiter;
        }
        _configuration = configuration; if (topologyChanged || addressesChanged) { RebuildMixer(); RefreshBusDependentWorkspaces(); } else { var previous = _rebuilding; _rebuilding = true; try { foreach (var refresh in _controlRefreshers) refresh(); SynchronizeSends(); RefreshEffectsWorkspace(); if (_workspace.Content is FrameworkElement { Tag: "topology" }) _workspace.Content = BuildTopology(); } finally { _rebuilding = previous; } } ConfigurationChanged();
    }
    private void NormalizeLegacyBusAddresses(MixerConfiguration configuration)
    {
        NormalizeLegacyInputEndpoints(configuration);
        // Capture all legacy candidates before assignment freezes the remaining legacy addresses.
        var candidates = configuration.Outputs.Where(bus => bus.BusAddress is null && (bus.DeviceId == "external" || _devices.Any(device => device.Id == bus.DeviceId && OutputBusRouting.TryGetVirtualBusNumber(device, out _)))).ToArray();
        bool migrated = candidates.Length > 0;
        foreach (var bus in candidates)
        {
            var deviceId = bus.DeviceId; var device = _devices.FirstOrDefault(item => item.Id == deviceId);
            if (device is not null && VirtualDeviceNaming.TryParse(device.IdentityName, out var role, out int index) && role == VirtualDeviceRole.Bus)
                OutputBusAddressing.AssignAddress(configuration, bus, $"B{index}");
            else OutputBusAddressing.AssignKind(configuration, bus, true);
            bus.DeviceId = deviceId; bus.Exclusive = false;
        }
        // Keep a persisted B number when the old render ID is replaced by the one-way
        // recording endpoint. The shared resolver refuses visible foreign/wrong-number IDs.
        foreach (var bus in configuration.Outputs.Where(bus => bus.DeviceId is not (null or "external" or "default") && OutputBusAddressing.IsVirtual(configuration, bus)))
        {
            if (!OutputBusRouting.TryResolveVirtualBusEndpoint(configuration, bus, _devices, out var endpoint, out _) || endpoint is null || endpoint.Id == bus.DeviceId) continue;
            bus.DeviceId = endpoint.Id; bus.Exclusive = false; migrated = true;
        }
        if (migrated && !_smokeTesting) _dirty = true;
    }
    private void NormalizeLegacyInputEndpoints(MixerConfiguration configuration)
    {
        foreach (var input in configuration.Inputs.Where(input => input.DeviceId is not (null or "external" or "default")))
        {
            // Resolve legacy endpoint generations through the same strict routing rules
            // as the engine, then keep own virtual sources as stable role/index aliases.
            if (!InputDeviceRouting.TryResolveInputEndpoint(input, _devices, out var endpoint, out _) || endpoint is null ||
                !VirtualDeviceNaming.TryParse(endpoint.IdentityName, out var role, out int number) || role != VirtualDeviceRole.Input || endpoint.IsCapture) continue;
            input.DeviceId = null; input.ExpectedDeviceName = VirtualDeviceNaming.GetInputName(number); input.Exclusive = false;
            if (!_smokeTesting) _dirty = true;
        }
    }
    private static ScrollViewer Scroll(UIElement content) { var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto }; scroll.Resources[SystemColors.ControlBrushKey] = Studio.Canvas; return scroll; }
    private static TextBlock Mono(string text, double size = 12, Brush? color = null) { var label = Text(text, size, color); label.FontFamily = new FontFamily("Consolas"); return label; }
}
