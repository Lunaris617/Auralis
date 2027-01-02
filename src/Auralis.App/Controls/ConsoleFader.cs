using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace Auralis.App.Controls;

/// <summary>A long-throw gain control; double-click or Home restores unity gain.</summary>
public sealed class ConsoleFader : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ConsoleFader),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, ValueChangedCallback, CoerceValue));
    public static readonly RoutedEvent ValueChangedEvent = EventManager.RegisterRoutedEvent(
        nameof(ValueChanged), RoutingStrategy.Bubble, typeof(RoutedPropertyChangedEventHandler<double>), typeof(ConsoleFader));

    private bool _dragging;
    private Point _dragStart;
    private double _valueStart;
    private static readonly Brush Well = ConsoleDrawing.ColorBrush("#080C11");
    private static readonly Pen WellEdge = new(ConsoleDrawing.ColorBrush("#303A47"), 1);
    private static readonly Pen Tick = new(ConsoleDrawing.ColorBrush("#53606C"), 1);
    private static readonly Brush Grip = ConsoleDrawing.ColorBrush("#60303D49");
    private static readonly Brush Highlight = ConsoleDrawing.ColorBrush("#A0FFFFFF");
    private static readonly Brush Shadow = ConsoleDrawing.ColorBrush("#77030609");
    private static readonly Brush Metal = BrushedMetal();
    private DrawingGroup? _scale;

    private static Brush BrushedMetal()
    {
        var metal = new LinearGradientBrush { StartPoint = new Point(.5, 0), EndPoint = new Point(.5, 1) };
        foreach (var (color, stop) in new[] {
            ("#F8FBFC", 0d), ("#B3C0C9", .09), ("#8594A2", .14),
            ("#D6DEE5", .43), ("#EFF3F5", .57), ("#ADB9C3", .84),
            ("#EBF0F4", .88), ("#738291", .93), ("#414F5D", 1d) })
            metal.GradientStops.Add(new GradientStop(ConsoleDrawing.ColorBrush(color).Color, stop));
        metal.Freeze();
        return metal;
    }

    public Brush Accent { get; init; } = ConsoleDrawing.Teal;

    public ConsoleFader()
    {
        Focusable = true; Cursor = Cursors.SizeNS; SnapsToDevicePixels = true;
        AutomationProperties.SetName(this, "通道增益");
        ToolTip = "滚轮每格微调 0.1 dB，按住 Shift 精细拖动，双击或 Home 归零。";
        IsEnabledChanged += (_, _) => InvalidateVisual();
    }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public event RoutedPropertyChangedEventHandler<double> ValueChanged { add => AddHandler(ValueChangedEvent, value); remove => RemoveHandler(ValueChangedEvent, value); }

    protected override Size MeasureOverride(Size availableSize) => ConsoleDrawing.MeasureWithin(availableSize, 63, 130);
    protected override AutomationPeer OnCreateAutomationPeer() => new ConsoleFaderAutomationPeer(this);
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    private double HalfHeight => ActualHeight < 156 ? 10 : ActualHeight < 240 ? 13 : 18;
    private double TrackTop => HalfHeight + 3;
    private double Travel => Math.Max(1, ActualHeight - 2 * TrackTop - 21);

    private Size _scaleSize;
    private double _scaleDpi;

    private DrawingGroup DrawScale(double axis)
    {
        var scale = new DrawingGroup();
        using (var dc = scale.Open())
        {
            dc.DrawRoundedRectangle(Well, WellEdge, new Rect(axis - 4, TrackTop - 4, 8, Travel + 8), 4, 4);
            int interval = Travel >= 265 ? 2 : Travel >= 144 ? 4 : 12;
            for (int db = 12; db >= -60; db -= interval)
            {
                double y = Math.Round(ToY(db));
                bool major = db % 12 == 0;
                double length = major ? 7 : 3;
                dc.DrawLine(Tick, new Point(axis - 8 - length, y), new Point(axis - 8, y));
                dc.DrawLine(Tick, new Point(axis + 8, y), new Point(axis + 8 + length, y));
                if (!major || (Travel < 105 && db is -12 or -36 or -48) || (Travel < 73 && db == 12)) continue;
                string label = db > 0 ? "+12" : db.ToString(CultureInfo.InvariantCulture);
                var text = ConsoleDrawing.Text(this, label, ActualWidth < 62 ? 9 : 10, db == 0 ? Accent : ConsoleDrawing.Muted, true);
                dc.DrawText(text, new Point(axis - (ActualWidth < 62 ? 18 : 21) - text.Width, y - text.Height / 2));
            }
        }
        scale.Freeze();
        return scale;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        double width = ActualWidth, height = ActualHeight;
        if (width < 30 || height < 50) return;
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
        double x = Math.Round(width * .65);
        double y = Math.Round(ToY(Value));
        // Layout can render twice before SizeChanged is delivered.
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_scale is null || _scaleSize != RenderSize || dpi != _scaleDpi)
        {
            _scale = DrawScale(x);
            _scaleSize = RenderSize;
            _scaleDpi = dpi;
        }
        drawing.DrawDrawing(_scale);
        drawing.DrawRoundedRectangle(Accent, null, new Rect(x - 1, y, 2, ToY(-60) + 1 - y), 1, 1);

        double h = HalfHeight;
        double half = Math.Min(h < 12 ? 14 : 17, Math.Floor(width * .25));
        var face = new Rect(x - half, y - h, half * 2, h * 2);
        drawing.DrawRoundedRectangle(Shadow, null, new Rect(face.X - 2, face.Y + 2, face.Width + 4, face.Height + 2), 4, 4);
        drawing.DrawRoundedRectangle(IsMouseOver || IsKeyboardFocused ? Accent : Well, null,
            new Rect(face.X - 1, face.Y - 1, face.Width + 2, face.Height + 2), 3, 3);
        drawing.DrawRoundedRectangle(Metal, null, face, 2, 2);
        for (int i = 5; i < h - 3; i += 4)
        {
            Ridge(y - i);
            Ridge(y + i - 1);
        }
        void Ridge(double top)
        {
            drawing.DrawRectangle(Grip, null, new Rect(face.X + 3, top, face.Width - 6, 1));
            drawing.DrawRectangle(Highlight, null, new Rect(face.X + 3, top + 1, face.Width - 6, 1));
        }
        drawing.DrawRectangle(Well, null, new Rect(face.X, y - 2, face.Width, 4));
        drawing.DrawRectangle(Accent, null, new Rect(face.X + 1, y - 1, face.Width - 2, 2));
        drawing.DrawRoundedRectangle(Well, null, new Rect(2, height - 20, width - 4, 18), 3, 3);
        var gain = Value.ToString("+0.0;−0.0;0.0", CultureInfo.InvariantCulture) + " dB";
        ConsoleDrawing.CenterText(drawing, this, gain, width < 60 ? 10 : 12, Accent, width / 2, height - 18, true);
        if (IsKeyboardFocused) ConsoleDrawing.FocusOutline(drawing, new Rect(1, 1, width - 2, height - 2));
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _wheelDelta = 0; InvalidateVisual(); }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e); if (!IsEnabled) return; Focus();
        if (e.ClickCount > 1) { SetCurrentValue(ValueProperty, 0.0); e.Handled = true; return; }
        _dragging = CaptureMouse(); _dragStart = e.GetPosition(this);
        if (_dragStart.Y < ActualHeight - 22 && Math.Abs(_dragStart.Y - ToY(Value)) > HalfHeight && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) SetCurrentValue(ValueProperty, FromY(_dragStart.Y));
        _valueStart = Value; e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
        var delta = (_dragStart.Y - e.GetPosition(this).Y) / Travel * 72;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) delta *= .1;
        SetCurrentValue(ValueProperty, Math.Round(_valueStart + delta, 2)); e.Handled = true;
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); if (!_dragging) return; _dragging = false; ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); _dragging = false; }
    private int _wheelDelta;
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!IsEnabled || e.Handled || e.Delta == 0) return;
        // Wheel events originate at the hit-tested element. Do not move keyboard focus.
        e.Handled = true;
        _wheelDelta += e.Delta;
        int steps = Math.DivRem(_wheelDelta, Mouse.MouseWheelDeltaForOneLine, out _wheelDelta);
        if (steps != 0) Adjust(steps * .1);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); if (!IsEnabled) return; var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? .1 : .5;
        switch (e.Key) { case Key.Up: case Key.Right: Adjust(step); break; case Key.Down: case Key.Left: Adjust(-step); break; case Key.PageUp: Adjust(3); break; case Key.PageDown: Adjust(-3); break; case Key.Home: SetCurrentValue(ValueProperty, 0.0); break; case Key.End: SetCurrentValue(ValueProperty, -60.0); break; default: return; }
        e.Handled = true;
    }

    private void Adjust(double amount) => SetCurrentValue(ValueProperty, Math.Round(Value + amount, 2));
    private double ToY(double value) => TrackTop + (12 - value) / 72 * Travel;
    private double FromY(double y) => Math.Clamp(12 - (y - TrackTop) / Travel * 72, -60, 12);
    private static object CoerceValue(DependencyObject owner, object value) => double.IsFinite((double)value) ? Math.Clamp((double)value, -60, 12) : 0.0;
    private static void ValueChangedCallback(DependencyObject owner, DependencyPropertyChangedEventArgs args)
    {
        var control = (ConsoleFader)owner;
        control.RaiseEvent(new RoutedPropertyChangedEventArgs<double>((double)args.OldValue, (double)args.NewValue, ValueChangedEvent));
        if (UIElementAutomationPeer.FromElement(control) is ConsoleFaderAutomationPeer peer) peer.NotifyValue((double)args.OldValue, (double)args.NewValue);
    }

    private sealed class ConsoleFaderAutomationPeer(ConsoleFader owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        protected override string GetClassNameCore() => nameof(ConsoleFader);
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        bool IRangeValueProvider.IsReadOnly => !owner.IsEnabled; double IRangeValueProvider.LargeChange => 3; double IRangeValueProvider.SmallChange => .5; double IRangeValueProvider.Minimum => -60; double IRangeValueProvider.Maximum => 12; double IRangeValueProvider.Value => owner.Value;
        void IRangeValueProvider.SetValue(double value) { if (!owner.IsEnabled) throw new ElementNotEnabledException(); if (!double.IsFinite(value) || value is < -60 or > 12) throw new ArgumentOutOfRangeException(nameof(value)); owner.SetCurrentValue(ValueProperty, value); }
        internal void NotifyValue(double oldValue, double newValue) => RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, oldValue, newValue);
    }
}
