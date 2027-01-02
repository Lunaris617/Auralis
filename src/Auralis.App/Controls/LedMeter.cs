using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Auralis.App.Controls;

/// <summary>Stereo sample-peak meter. Unlit segments represent silence; no generated levels are used.</summary>
public sealed class LedMeter : FrameworkElement
{
    private double _leftDb = -60, _rightDb = -60, _rmsDb = -60, _leftHold = -60, _rightHold = -60;
    private long _leftHoldAt, _rightHoldAt;
    private static readonly Brush Off = ConsoleDrawing.ColorBrush("#344049");
    private static readonly Brush[] Range = [ConsoleDrawing.Teal, ConsoleDrawing.Amber, ConsoleDrawing.Red];
    private static readonly double[] Limits = [-60, -9, -3, 0];
    private static readonly Brush Hold = ConsoleDrawing.ColorBrush("#E0E5E9");

    // A shared tile separates the LEDs without drawing dozens of rectangles per sample.
    private static readonly Brush Separators = LedMask();
    private static Brush LedMask()
    {
        var tile = new DrawingBrush(new GeometryDrawing(ConsoleDrawing.ColorBrush("#A5101519"), null,
            new RectangleGeometry(new Rect(0, 0, 1, 1))))
        {
            ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 5),
            ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 1, 5),
            TileMode = TileMode.Tile
        };
        tile.Freeze();
        return tile;
    }

    public LedMeter() { SnapsToDevicePixels = true; IsHitTestVisible = false; AutomationProperties.SetName(this, "立体声电平表"); }
    protected override Size MeasureOverride(Size availableSize) => ConsoleDrawing.MeasureWithin(availableSize, 33, 130);
    protected override AutomationPeer OnCreateAutomationPeer() => new MeterAutomationPeer(this);

    public void Update(float peakLeft, float peakRight, float rms = 0)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Update(peakLeft, peakRight, rms))); return; }
        var before = (_leftDb, _rightDb, _leftHold, _rightHold);
        _leftDb = Decibels(peakLeft); _rightDb = Decibels(peakRight); _rmsDb = Decibels(rms);
        var now = Environment.TickCount64; UpdateHold(_leftDb, ref _leftHold, ref _leftHoldAt, now); UpdateHold(_rightDb, ref _rightHold, ref _rightHoldAt, now);
        if (before != (_leftDb, _rightDb, _leftHold, _rightHold)) InvalidateVisual();
    }

    public void Clear()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(Clear); return; }
        if (_leftDb == -60 && _rightDb == -60 && _leftHold == -60 && _rightHold == -60 && _rmsDb == -60) return;
        _leftDb = _rightDb = _rmsDb = _leftHold = _rightHold = -60; _leftHoldAt = _rightHoldAt = 0; InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (ActualWidth < 14 || ActualHeight < 50) return;
        var span = ActualHeight - 41;
        var center = ActualWidth / 2;
        var bar = Math.Min(10, Math.Floor((ActualWidth - 5) / 2));
        DrawBar(center - 1 - bar, _leftDb, _leftHold);
        DrawBar(center + 1, _rightDb, _rightHold);
        double peak = Math.Max(_leftDb, _rightDb);
        var value = peak <= -60 ? "−∞" : peak.ToString("0", CultureInfo.InvariantCulture);
        ConsoleDrawing.CenterText(drawing, this, value, 11, peak > -1 ? ConsoleDrawing.Red : ConsoleDrawing.Muted, center, ActualHeight - 19, true);

        double Y(double db) => 10 - db / 60 * span;
        void DrawBar(double x, double level, double held)
        {
            drawing.DrawRoundedRectangle(Off, null, new Rect(x, 10, bar, span), 2, 2);
            for (int i = 0; i < Range.Length && level > Limits[i]; i++)
            {
                var top = Y(Math.Min(level, Limits[i + 1]));
                drawing.DrawRectangle(Range[i], null, new Rect(x, top, bar, Y(Limits[i]) - top));
            }
            drawing.DrawRectangle(Separators, null, new Rect(x, 10, bar, span));
            if (held > -60) drawing.DrawRectangle(Hold, null, new Rect(x, Y(held), bar, 1));
        }
    }

    private static void UpdateHold(double value, ref double held, ref long at, long now)
    {
        if (value >= held) { held = value; at = now; }
        else if (now - at > 1200) { held = value; at = now; }
    }
    private static double Decibels(float value) => !float.IsFinite(value) || value <= .001f ? -60 : Math.Clamp(20 * Math.Log10(value), -60, 0);

    private sealed class MeterAutomationPeer(LedMeter owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(LedMeter); protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ProgressBar;
        protected override string GetHelpTextCore() => $"左声道 {owner._leftDb:0.0} dBFS，右声道 {owner._rightDb:0.0} dBFS，RMS {owner._rmsDb:0.0} dBFS";
    }
}
