using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Auralis.Core;

namespace Auralis.App;

public sealed partial class MainWindow
{
    // One drawing surface for up to 100 sends. Static geometry is rebuilt only on resize.
    private sealed class RouteBranches(int inputs, string[] addresses) : FrameworkElement
    {
        private sealed class Branch(AudioRoute route, int row, int column, SignalNode source,
            SignalNode target, bool blocked, int channels)
        {
            public readonly AudioRoute Route = route;
            public readonly int Row = row, Column = column;
            public readonly bool Blocked = blocked;
            public readonly Brush Color = target.Accent;
            public bool Active, Visible = true;
            public long HeldUntil;
            public double Start, End, Entry, Exit;
            public StreamGeometry? Curve;
            private readonly float _gain = MathF.Pow(10, route.GainDb / 20);
            public bool Matches(string id) => Route.InputId == id || Route.OutputId == id;

            // These are channel peaks, not phase-coherent samples. Require signal at both
            // ends and a nonzero path through the selected map before lighting a send.
            public bool HasSignal()
            {
                const float threshold = .0005011872f;
                if (Blocked || target.Level < threshold || source.Send is not { } peaks) return false;
                for (int d = 0; d < channels; d++)
                {
                    if (Route.ChannelMatrix is { } matrix)
                    {
                        float sum = 0;
                        for (int s = 0; s < Math.Min(channels, peaks.Count); s++)
                            sum += peaks[s] * Math.Abs(matrix[d * channels + s]);
                        if (sum * _gain >= threshold) return true;
                    }
                    else
                    {
                        int index = Route.ChannelMap?[d] ?? d;
                        if (index >= 0 && index < peaks.Count && peaks[index] * _gain >= threshold) return true;
                    }
                }
                return false;
            }
        }

        private readonly List<Branch> _edges = [];
        private readonly Dictionary<(Brush, bool, bool), Pen> _pens = [];
        private readonly Dictionary<(int, bool), FormattedText> _labels = [];
        private static readonly Brush Idle = Studio.ColorOf("#647D99"), Off = Studio.ColorOf("#435268");
        private static readonly Pen Halo = Glow();
        private static Pen Glow()
        {
            var pen = new Pen(Studio.ColorOf("#2155E5CB"), 8);
            pen.Freeze();
            return pen;
        }
        private string? _focus;
        private Size _geometrySize;
        public int Total => _edges.Count;
        public bool Dense { get; private set; }

        public void Add(AudioRoute route, int row, int column, SignalNode source, SignalNode target, bool blocked, int channels) =>
            _edges.Add(new(route, row, column, source, target, blocked, channels));

        public void Prepare()
        {
            int crossings = 0;
            foreach (var edge in _edges)
            {
                var from = _edges.Where(e => e.Row == edge.Row).OrderBy(e => e.Column).ToArray();
                var to = _edges.Where(e => e.Column == edge.Column).OrderBy(e => e.Row).ToArray();
                edge.Entry = Offset(from, edge);
                edge.Exit = Offset(to, edge);
                crossings += _edges.Count(e => e.Row < edge.Row && e.Column > edge.Column);
            }
            Dense = Total > 16 || crossings > 10;
            static double Offset(Branch[] list, Branch e) =>
                (Array.IndexOf(list, e) - (list.Length - 1) / 2d) * Math.Min(8, 40d / list.Length);
        }

        public HashSet<string> FocusChannel(string? id)
        {
            _focus = id;
            HashSet<string> related = [];
            if (id != null) related.Add(id);
            foreach (var edge in _edges)
            {
                edge.Visible = id is null || edge.Matches(id);
                if (!edge.Visible || id is null) continue;
                related.Add(edge.Route.InputId);
                related.Add(edge.Route.OutputId);
            }
            InvalidateVisual();
            return related;
        }

        public string Describe(string id, MixerConfiguration config)
        {
            var input = config.Inputs.FirstOrDefault(i => i.Id == id);
            var parts = _edges.Where(e => e.Matches(id)).Select(e =>
                (input == null ? config.Inputs[e.Row].Name : addresses[e.Column]) + $"  {GainText(e.Route.GainDb)}");
            string ends = string.Join("   /   ", parts);
            if (ends.Length == 0) return "此通道尚未连接";
            return input == null ? config.Outputs.First(o => o.Id == id).Name + "  ←  " + ends : input.Name + "  →  " + ends;
        }

        public int Refresh(bool running)
        {
            int total = 0;
            bool changed = false, animate = false;
            long now = Environment.TickCount64;
            foreach (var edge in _edges)
            {
                if (!running) edge.HeldUntil = 0;
                else if (edge.HasSignal()) edge.HeldUntil = now + 160;
                bool active = running && edge.HeldUntil > now;
                changed |= edge.Active != active;
                edge.Active = active;
                if (active) { total++; animate |= edge.Visible; }
            }
            if (changed || (animate && SystemParameters.ClientAreaAnimation && (!Dense || _focus != null)))
                InvalidateVisual();
            return total;
        }

        private Pen Stroke(Brush brush, bool active = false, bool dashed = false)
        {
            if (_pens.TryGetValue((brush, active, dashed), out var pen)) return pen;
            pen = new Pen(brush, active ? 2.15 : 1.35);
            if (dashed) pen.DashStyle = DashStyles.Dash;
            pen.Freeze();
            _pens.Add((brush, active, dashed), pen);
            return pen;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 1 || h < 1) return;
            if (Dense && _focus == null)
            {
                DrawMatrix(dc, w, h);
                return;
            }
            if (RenderSize != _geometrySize)
            {
                _geometrySize = RenderSize;
                foreach (var edge in _edges)
                {
                    double a = edge.Start = h * (edge.Row + .5) / inputs + edge.Entry;
                    double b = edge.End = h * (edge.Column + .5) / addresses.Length + edge.Exit;
                    var path = new StreamGeometry();
                    using (var ctx = path.Open())
                    {
                        ctx.BeginFigure(new Point(0, a), false, false);
                        ctx.BezierTo(new Point(w * .44, a), new Point(w * .56, b), new Point(w, b), true, true);
                    }
                    path.Freeze();
                    edge.Curve = path;
                }
            }
            double phase = Environment.TickCount64 % 1750 / 1750d;
            for (int pass = 0; pass < 2; pass++)
            foreach (var e in _edges)
            {
                if (!e.Visible || e.Active != (pass == 1)) continue;
                Brush line = e.Active ? e.Color : e.Blocked ? Off : _focus == null ? Idle : Studio.Soft;
                var stroke = Stroke(line, e.Active, e.Blocked);
                if (e.Active) dc.DrawGeometry(null, Halo, e.Curve);
                dc.DrawGeometry(null, stroke, e.Curve);
                dc.DrawEllipse(e.Active ? Teal : line, null, new Point(2, e.Start), 2.8, 2.8);
                dc.DrawLine(Stroke(line), new Point(w - 9, e.End - 4), new Point(w - 2, e.End));
                dc.DrawLine(Stroke(line), new Point(w - 9, e.End + 4), new Point(w - 2, e.End));
                if (!e.Active) continue;
                for (int p = 3; p >= 0; p--)
                {
                    double t = SystemParameters.ClientAreaAnimation ? (1 + phase + e.Row * .17 - p * .014) % 1 : .5;
                    double u = 1 - t, blend = t * t * (3 - 2 * t);
                    var point = new Point(w * (1.32 * t * u * u + 1.68 * t * t * u + t * t * t),
                        e.Start + blend * (e.End - e.Start));
                    double radius = 3.5 - .75 * p;
                    dc.DrawEllipse(p == 0 ? Studio.Ink : line, null, point, radius, radius);
                }
            }
        }

        private void DrawMatrix(DrawingContext dc, double w, double h)
        {
            double pitch = (w - 26) / addresses.Length;
            for (int i = 0; i < inputs; i++)
            {
                double y = (i + .5) * h / inputs;
                dc.DrawLine(Stroke(Studio.Edge), new Point(0, y), new Point(w - 7, y));
                for (int j = 0; j < addresses.Length; j++)
                    dc.DrawEllipse(Off, null, new Point(13 + (j + .5) * pitch, y), 2, 2);
            }
            foreach (var edge in _edges)
            {
                double x = 13 + (edge.Column + .5) * pitch, y = (edge.Row + .5) * h / inputs;
                double width = Math.Min(pitch - 2, 49);
                var color = edge.Blocked ? Idle : edge.Color;
                dc.DrawRoundedRectangle(edge.Active ? edge.Color : Studio.Surface, Stroke(color, false, edge.Blocked),
                    new Rect(x - width / 2, y - 12, width, 24), 5, 5);
                var key = (edge.Column, edge.Active);
                if (!_labels.TryGetValue(key, out var label))
                {
                    label = new FormattedText(addresses[edge.Column], CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface("Consolas"), 11, edge.Active ? Studio.Canvas : Studio.Soft, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    _labels.Add(key, label);
                }
                dc.DrawText(label, new Point(x - label.Width / 2, y - label.Height / 2));
            }
        }
    }
}
