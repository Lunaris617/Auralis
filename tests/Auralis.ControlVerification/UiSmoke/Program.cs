using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Auralis.App;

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
            if (!pages.Select(p => p.Key).SequenceEqual(["console", "effects", "apps", "media", "asio", "devices"]))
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
            Console.WriteLine("PASS console navigation, 100 sends and bidirectional bus display.");
        }
        finally
        {
            window.DisposeForSmokeTest();
            app.Shutdown();
        }
    }
}
