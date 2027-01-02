using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Auralis.Core.Control;

namespace Auralis.App;

public sealed partial class MainWindow
{
    // Lifespan is one topology view. No audio controls, processes or native icons are retained.
    private sealed class TopologySessions
    {
        private readonly Dictionary<string, string> _sources;
        private readonly Dictionary<string, SignalNode> _nodes;
        private readonly HashSet<string> _endpoints;
        private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        private readonly Dictionary<string, BitmapSource?> _icons = new(StringComparer.OrdinalIgnoreCase);
        private bool _reading;
        private int _generation;

        public TopologySessions(Dictionary<string, string> sources, Dictionary<string, SignalNode> nodes)
        {
            _sources = sources;
            _nodes = nodes;
            _endpoints = sources.Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
            _timer.Tick += (_, _) => Refresh();
        }

        public void SetLive(bool live)
        {
            if (live == _timer.IsEnabled || _endpoints.Count == 0) return;
            _generation++;
            if (!live) { _timer.Stop(); return; }
            _timer.Start();
            Refresh();
        }

        private sealed record Session(WindowsAudioSessionInfo Info, BitmapSource? Icon);

        private async void Refresh()
        {
            if (_reading || !_timer.IsEnabled) return;
            _reading = true;
            int ticket = _generation;
            try
            {
                var data = await Task.Run(() =>
                {
                    var snapshot = new WindowsAudioSessions().ReadSnapshot(_endpoints);
                    return snapshot.Endpoints.ToDictionary(e => e.Id, e => e.Sessions
                        .OrderByDescending(s => s.IsActive && !s.IsMuted)
                        .GroupBy(s => (s.ProcessId, s.DisplayName)).Select(group => group.First())
                        .Select((s, i) => new Session(s, i < 3 ? Icon(s.ProcessId) : null)).ToArray(), StringComparer.OrdinalIgnoreCase);
                });
                if (ticket != _generation) return;
                foreach (var (id, endpoint) in _sources)
                    Show(_nodes[id], data.GetValueOrDefault(endpoint, []));
            }
            catch (Exception)
            {
                // A disconnected endpoint or a closed session must not leave stale process badges.
                if (ticket == _generation)
                    foreach (var id in _sources.Keys) Show(_nodes[id], []);
            }
            finally { _reading = false; }
        }

        private static void Show(SignalNode node, Session[] list)
        {
            var summary = string.Join("\n", list.Select(s =>
                $"{s.Info.DisplayName}   ·   PID {s.Info.ProcessId}   ·   {(s.Info.IsMuted ? "静音" : s.Info.IsActive ? "活动" : "待机")}   {s.Info.Volume:P0}"));
            if (node.SessionSummary == summary) return;
            node.SessionSummary = summary;
            var panel = node.Apps;
            panel.Children.Clear();
            panel.ToolTip = list.Length > 0 ? summary : null;
            foreach (var s in list.Take(3))
            {
                FrameworkElement mark = s.Icon != null ? new Image { Source = s.Icon, Width = 16, Height = 16 }
                    : Studio.Icon(s.Info.IsSystemSounds ? "devices" : "apps", 15, Studio.Soft);
                mark.Margin = new Thickness(0, 0, 4, 0);
                mark.Opacity = s.Info.IsMuted || !s.Info.IsActive ? .52 : 1;
                panel.Children.Add(mark);
            }
            if (list.Length == 0) return;
            var label = Studio.Label(list.Length > 1 ? $"{list[0].Info.DisplayName} +{list.Length - 1}" : list[0].Info.DisplayName, 11.5, Studio.Ink);
            label.Margin = new Thickness(0, 0, 8, 0);
            label.MaxWidth = 108;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            panel.Children.Add(label);
        }

        private BitmapSource? Icon(uint pid)
        {
            if (pid is 0 or > int.MaxValue) return null;
            nint handle = 0;
            try
            {
                using var process = Process.GetProcessById((int)pid);
                if (process.MainModule?.FileName is not { Length: > 0 } path) return null;
                if (_icons.TryGetValue(path, out var cached)) return cached;
                if (_icons.Count == 32) _icons.Clear();
                if (ExtractIconEx(path, 0, 0, out handle, 1) != 1 || handle == 0) return _icons[path] = null;
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(16, 16));
                bitmap.Freeze();
                return _icons[path] = bitmap;
            }
            catch (Exception) { return null; } // Some system sessions do not permit module lookup.
            finally { if (handle != 0) DestroyIcon(handle); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string path, int index, nint large, out nint small, uint count);
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(nint icon);
    }
}
