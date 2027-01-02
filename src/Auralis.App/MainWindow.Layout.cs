using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Media;
using Auralis.App.Controls;
using Auralis.Core;

namespace Auralis.App;

public sealed partial class MainWindow
{
    private bool _adaptiveLayoutVerified;
    private int _controlBindingChecks;

    private void UpdateStripWidths()
    {
        if (_stripScroll is null || _stripHost.Children.Count == 0) return;
        double windowWidth = Content is FrameworkElement { ActualWidth: > 0 } content ? content.ActualWidth : Width;
        _formatReadout.Visibility = windowWidth < 840 ? Visibility.Collapsed : Visibility.Visible;
        if (_bufferLabel is not null) _bufferLabel.Visibility = windowWidth >= 950 ? Visibility.Visible : Visibility.Collapsed;
        double viewport = _stripScroll.ViewportWidth > 0 ? _stripScroll.ViewportWidth : windowWidth - RailWidth - 28;
        _sources.Columns = _configuration.Inputs.Count;
        _sinks.Columns = _configuration.Outputs.Count;
        _stripHost.MinWidth = Math.Max(520, _showOutputs ? _sinks.Columns * OutputWidth : _sources.Columns * InputWidth);
        _stripHost.Width = Math.Max(_stripHost.MinWidth, Math.Floor(viewport));
        _stripHost.MinHeight = _stripHost.Width < 840 ? 540 : 465;
        _stripHost.Height = Math.Max(_stripHost.MinHeight, Math.Floor(_stripScroll.ViewportHeight));
    }

    private void ArrangeSmokeSurface()
    {
        var surface = (FrameworkElement)Content;
        var size = new Size(Math.Max(1, Width), Math.Max(1, Height));
        surface.Measure(size); surface.Arrange(new Rect(new Point(), size)); surface.UpdateLayout();
        UpdateStripWidths(); surface.UpdateLayout();
    }

    internal void VerifyAdaptiveLayout()
    {
        var original = _configuration;
        var selected = _selectedId;
        var width = Width;
        var height = Height;
        try
        {
            foreach (var (inputs, outputs) in new[] { (1, 1), (3, 3), (5, 5), (3, 10), (10, 3), (10, 10) })
            {
                _configuration = MixerConfiguration.CreateDefault(inputs, outputs);
                RebuildMixer();
                foreach (var size in new[] { new Size(820, 640), new Size(1220, 780), new Size(1360, 720), new Size(1360, 836), new Size(1450, 910) })
                {
                    Width = size.Width;
                    Height = size.Height;
                    VerifyStartup();
                    foreach (bool outputPage in new[] { false, true })
                    {
                        SelectChannel(outputPage ? _configuration.Outputs[^1].Id : _configuration.Inputs[^1].Id);
                        ArrangeSmokeSurface();
                        var bank = outputPage ? _sinks : _sources;
                        if (bank.Visibility != Visibility.Visible || (outputPage ? _sources : _sinks).Visibility != Visibility.Collapsed ||
                            bank.Children.Cast<Border>().Any(strip => strip.ActualWidth < 94 || strip.ActualHeight < 280 ||
                                VisualDescendants<ConsoleFader>(strip).Single().ActualHeight < 90 ||
                                VisualDescendants<LedMeter>(strip).Single().ActualHeight < 90) ||
                            (!outputPage && _sendToggles.Any(s => s.Button.ActualWidth < 20 || s.Button.ActualHeight < 21)) ||
                            (Width >= 1220 && (_stripScroll!.ScrollableWidth > 1 || _stripScroll.ScrollableHeight > 1)))
                            throw new InvalidOperationException($"混音台布局异常 {inputs}×{outputs} / {outputPage} @ {Width}×{Height}，最小推子高度 {VisualDescendants<ConsoleFader>(bank).Min(c => c.ActualHeight)}，滚动范围 {_stripScroll?.ScrollableWidth} / {_stripScroll?.ScrollableHeight}");
                    }
                    if (Width != size.Width || Height != size.Height) throw new InvalidOperationException("选择通道改变了窗口尺寸。");
                }
            }
        }
        finally
        {
            _configuration = original;
            _selectedId = selected;
            Width = width;
            Height = height;
            RebuildMixer();
            ArrangeSmokeSurface();
        }
        VerifyBusAddressing();
        VerifyControlBindings();
        _adaptiveLayoutVerified = true;
    }

    private void VerifyControlBindings()
    {
        if (!_smokeTesting) throw new InvalidOperationException("控件验证只能在无音频设备烟测中运行。");
        var original = _configuration; var selected = _selectedId; var width = Width; var height = Height;
        int checks = 0;
        void Check(bool valid, string detail) { if (!valid) throw new InvalidOperationException("控件绑定验证失败：" + detail); checks++; }
        static IRangeValueProvider Range(FrameworkElement element) => (IRangeValueProvider)(UIElementAutomationPeer.CreatePeerForElement(element)?.GetPattern(PatternInterface.RangeValue) ?? throw new InvalidOperationException("增益控件缺少 RangeValue 自动化接口。"));
        try
        {
            _configuration = original.Clone(); _selectedId = _configuration.Inputs[0].Id; RebuildMixer(); ArrangeSmokeSurface();
            string inputId = _configuration.Inputs[0].Id; var inputStrip = _stripBorders[inputId];
            var fader = VisualDescendants<ConsoleFader>(inputStrip).Single(); var inputRange = Range(fader);
            inputRange.SetValue(-12.5); Check(Input(inputId).GainDb == -12.5f && fader.Value == -12.5, "输入推子未写入当前通道的 dB 值");
            void Wheel(int delta)
            {
                var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, delta)
                    { RoutedEvent = UIElement.MouseWheelEvent };
                fader.RaiseEvent(wheel);
                Check(wheel.Handled && !fader.IsKeyboardFocused, "滚轮微调不应滚动页面或抢焦点");
            }
            Wheel(60); Wheel(60); Wheel(-240);
            Check(Math.Abs(Input(inputId).GainDb + 12.6) < .0001, "滚轮步长或方向不正确");
            inputRange.SetValue(-12.5);
            var retiredInput = Input(inputId); _configuration = _configuration.Clone();
            inputRange.SetValue(-24.25); Check(Input(inputId).GainDb == -24.25f && retiredInput.GainDb == -12.5f, "配置替换后的输入推子写入了旧对象");
            inputRange.SetValue(-60); Check(Input(inputId).GainDb == -60, "输入推子下限未传递");
            inputRange.SetValue(12); Check(Input(inputId).GainDb == 12, "输入推子上限未传递");
            inputRange.SetValue(0); Check(Input(inputId).GainDb == 0, "输入推子单位增益未传递");
            var pan = VisualDescendants<RotaryKnob>(inputStrip).Single(control => control.Label == "声像");
            double targetPan = Math.Abs(retiredInput.Pan - .37) < .00001 ? -.37 : .37;
            Range(pan).SetValue(targetPan); Check(Math.Abs(Input(inputId).Pan - targetPan) < .00001 && Input(inputId).Pan != retiredInput.Pan, "配置替换后的声像旋钮写入了旧对象");
            var mute = VisualDescendants<ToggleButton>(inputStrip).Single(control => Equals(control.Tag, "mute"));
            bool oldMute = retiredInput.Muted; mute.IsChecked = !oldMute; Check(Input(inputId).Muted != oldMute && retiredInput.Muted == oldMute, "静音未修改当前通道");
            var send = _sendToggles.First(item => item.Input == inputId); var retiredRoute = Route(send.Input, send.Output); bool beforeSend = retiredRoute.Enabled;
            _configuration = _configuration.Clone(); send.Button.IsChecked = !beforeSend; Check(Route(send.Input, send.Output).Enabled != beforeSend && retiredRoute.Enabled == beforeSend, "输出通道发送修改了旧路由");
            SelectChannel(_configuration.Outputs[0].Id); ArrangeSmokeSurface();
            string outputId = _configuration.Outputs[0].Id; var outputStrip = _stripBorders[outputId];
            var outputRange = Range(VisualDescendants<ConsoleFader>(outputStrip).Single());
            outputRange.SetValue(-6.5); Check(Output(outputId).GainDb == -6.5f, "输出推子未传递 dB 值");
            var retiredOutput = Output(outputId); _configuration = _configuration.Clone();
            outputRange.SetValue(-31.5); Check(Output(outputId).GainDb == -31.5f && retiredOutput.GainDb == -6.5f, "配置替换后的输出推子写入了旧对象");
            var delay = VisualDescendants<RotaryKnob>(outputStrip).Single(control => control.Label == "延时" && control.Maximum == 2000); double previousDelay = retiredOutput.Processing.DelayMs;
            Range(delay).SetValue(previousDelay == 123 ? 124 : 123); Check(Output(outputId).Processing.DelayMs != previousDelay && retiredOutput.Processing.DelayMs == previousDelay, "配置替换后的延时旋钮写入了旧对象");
            _controlBindingChecks = checks;
        }
        finally
        {
            _configuration = original; _selectedId = selected;
            RebuildMixer(); Width = width; Height = height; ArrangeSmokeSurface();
        }
    }

    private static IEnumerable<T> VisualDescendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index); if (child is T match) yield return match;
            foreach (var descendant in VisualDescendants<T>(child)) yield return descendant;
        }
    }

    private object GetLayoutDiagnostics()
    {
        var content = (FrameworkElement)Content; var work = SystemParameters.WorkArea;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        var stripBounds = _stripBorders.Select(pair => new { id = pair.Key, width = pair.Value.ActualWidth, height = pair.Value.ActualHeight }).ToArray();
        return new
        {
            units = "WPF device independent pixels",
            dpi = new { scaleX = dpi.DpiScaleX, scaleY = dpi.DpiScaleY, pixelsPerDip = dpi.PixelsPerDip },
            adaptiveLayoutChecksPassed = _adaptiveLayoutVerified,
            controlBindingChecksPassed = _controlBindingChecks,
            busAddressChecksPassed = _busAddressChecksPassed,
            legacyBusMigrationChecksPassed = _legacyBusMigrationChecksPassed,
            outputAddresses = _configuration.Outputs.Select(bus => new { id = bus.Id, address = OutputBusAddressing.GetAddress(_configuration, bus), deviceId = bus.DeviceId, description = BusDescription(bus.Id) }).ToArray(),
            window = new { width = Width, height = Height, minWidth = MinWidth, minHeight = MinHeight },
            workArea = new { left = work.Left, top = work.Top, width = work.Width, height = work.Height },
            content = new { width = content.ActualWidth, height = content.ActualHeight },
            toolbar = new (string name, FrameworkElement control)[] { ("start", _startButton), ("stop", _stopButton), ("engineBuffer", _bufferChoice), ("mixFormat", _formatReadout), ("driverState", _driverState), ("refresh", _refreshButton) }.Select(item => { bool attached = item.control.IsDescendantOf(content); var point = attached ? item.control.TranslatePoint(new Point(), content) : new Point(); return new { name = item.name, left = point.X, right = point.X + item.control.ActualWidth, width = item.control.ActualWidth, visible = attached && item.control.Visibility == Visibility.Visible }; }).ToArray(),
            inspectorWidth = 0,
            channelBank = new { selectedTab = _showOutputs ? "outputs" : "inputs", selectedChannelId = _selectedId, actualWidth = _stripHost.ActualWidth, desiredWidth = _stripHost.DesiredSize.Width, count = _showOutputs ? _sinks.Columns : _sources.Columns },
            channelScroll = new { viewportWidth = _stripScroll?.ViewportWidth, extentWidth = _stripScroll?.ExtentWidth, horizontalRange = _stripScroll?.ScrollableWidth, viewportHeight = _stripScroll?.ViewportHeight, extentHeight = _stripScroll?.ExtentHeight, verticalRange = _stripScroll?.ScrollableHeight },
            strips = stripBounds
        };
    }
}
