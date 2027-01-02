using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Auralis.App;
using Auralis.Core;
using System.Windows.Media;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        var window = new MainWindow();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var type = typeof(MainWindow);
        T Read<T>(string name) => (T)type.GetField(name, flags)!.GetValue(window)!;
        void Invoke(string name, params object[] args) => type.GetMethod(name, flags)!.Invoke(window, args);

        try
        {
            Invoke("BeginSmokeTesting");
            Invoke("ConfigureSmokeChannels", 10, 10);
            Invoke("ConfigureSmokeMixedBuses");
            window.VerifyStartup();
            var pages = Read<List<(Button Button, string Key)>>("_navigation");
            if (!pages.Select(p => p.Key).SequenceEqual(["console", "topology", "effects", "apps", "media", "asio", "devices", "settings"]))
                throw new InvalidOperationException("Unexpected console navigation.");
            foreach (var name in new[] { "ControlWorkspace", "NetworkWorkspace", "ChannelRoutingWorkspace" })
                if (type.Assembly.GetType("Auralis.App.Workspaces." + name) != null)
                    throw new InvalidOperationException($"Retired workspace present: {name}");

            var sends = Read<List<(ToggleButton Button, string Input, string Output)>>("_sendToggles");
            if (sends.Select(s => (s.Input, s.Output)).Distinct().Count() != 100)
                throw new InvalidOperationException("Incomplete 10 by 10 mixer.");
            var path = Read<TextBlock>("_pathLabel");
            var send = sends.Last(s => Equals(s.Button.Content, "B1"));
            Invoke("SelectChannel", send.Input);
            send.Button.IsChecked = true;
            Invoke("HighlightPath", send.Input, send.Output);
            if (!path.Text.Contains("→") || !path.Text.Contains("B1") || path.Text.Contains("未连接"))
                throw new InvalidOperationException("Input send does not show its destination.");
            Invoke("SelectChannel", send.Output);
            if (!path.Text.StartsWith("B1") || !path.Text.Contains("←"))
                throw new InvalidOperationException("Output selection does not show its sources.");
            var config = Read<MixerConfiguration>("_configuration");
            foreach (var route in config.Routes) route.Enabled = true;
            config.Outputs[9].Muted = true;
            config.Inputs[9].Muted = true;
            config.Routes.Single(r => r.InputId == "in-1" && r.OutputId == "out-1").ChannelMap = [-1, -1];
            config.Routes.Single(r => r.InputId == "in-2" && r.OutputId == "out-2").ChannelMatrix = [0, 0, 0, 0];
            config.Routes.Single(r => r.InputId == "in-3" && r.OutputId == "out-3").GainDb = -60;
            var source = config.Inputs.Select((i,n) => new MeterReading(i.Id, .5f, .5f, .1f) { SendPeaks = n == 8 ? [0f, 0f] : [.1f, .2f] }).ToArray();
            var output = config.Outputs.Select((o,n) => new MeterReading(o.Id, n == 8 ? 0f : .3f, 0f, .1f)).ToArray();
            var status = new EngineStatus(true, "fixture", source, output, 0, 10);
            var host = Read<ContentControl>("_workspace");

            void VerifyGraph(int expected, string snapshot, string target)
            {
                Invoke("SwitchWorkspace", "topology");
                var page = (FrameworkElement)host.Content;
                var update = (Action<EngineStatus>)page.GetType().GetProperty("UpdateMeters")!.GetValue(page)!;
                int Count() => (int)page.GetType().GetProperty("ActiveCount")!.GetValue(page)!;
                update(status);
                if (Count() != expected) throw new InvalidOperationException($"Expected {expected} active paths, saw {Count()}");
                window.SaveSnapshot("artifacts/" + snapshot + ".png");
                update(status with { IsRunning = false });
                if (Count() != 0) throw new InvalidOperationException("Stopped engine retained active paths");
                var cards = Children(page).OfType<Button>().Where(b => b.Tag is string).ToArray();
                if (cards.Length != 20) throw new InvalidOperationException("Missing topology nodes");
                cards.Single(b => Equals(b.Tag, target)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (Read<string>("_selectedId") != target || Read<bool>("_showOutputs") != target.StartsWith("out-") ||
                    !ReferenceEquals(host.Content, Read<FrameworkElement>("_consoleWorkspace")))
                    throw new InvalidOperationException("Topology card did not open the expected mixer page");
            }
            VerifyGraph(61, "matrix-live", "out-10");
            foreach (var route in config.Routes)
                route.Enabled = route.InputId[3..] == route.OutputId[4..] || route.InputId == "in-4" && route.OutputId == "out-2";
            VerifyGraph(6, "flow-live", "in-10");
            Console.WriteLine("PASS console navigation, 100 sends, active paths, silence, channel maps, direct jump to either bank.");
            static IEnumerable<DependencyObject> Children(DependencyObject parent)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    yield return child;
                    foreach (var nested in Children(child)) yield return nested;
                }
            }
        }
        finally
        {
            window.DisposeForSmokeTest();
            app.Shutdown();
        }
    }
}
