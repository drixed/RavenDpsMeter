using System.Windows;

namespace RavenDpsMeter.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // --replay file: show a recorded fight instead of the live game, for checking the window without playing
        int at = Array.IndexOf(e.Args, "--replay");
        new MainWindow(at >= 0 && at + 1 < e.Args.Length ? e.Args[at + 1] : null).Show();
    }
}
