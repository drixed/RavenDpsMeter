using System.IO;
using System.Windows;

namespace RavenDpsMeter.App;

public partial class App : Application
{
    private int failed;

    public App()
    {
        // without these an error while starting closes the program with no word at all
        DispatcherUnhandledException += (_, e) => { e.Handled = true; Fail(e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Fail(e.ExceptionObject as Exception);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // --replay file: show a recorded fight instead of the live game, for checking the window without playing
        int at = Array.IndexOf(e.Args, "--replay");
        try { new MainWindow(at >= 0 && at + 1 < e.Args.Length ? e.Args[at + 1] : null).Show(); }
        catch (Exception x) { Fail(x); }
    }

    private void Fail(Exception? error)
    {
        if (Interlocked.Exchange(ref failed, 1) == 1) return;
        string text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {Environment.OSVersion}  .NET {Environment.Version}\n{error}\n";
        string log = Path.Combine(AppContext.BaseDirectory, "crash.log");
        try { File.AppendAllText(log, text); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            log = Path.Combine(Path.GetTempPath(), "RavenDpsMeter-crash.log");
            try { File.AppendAllText(log, text); } catch (Exception y) when (y is IOException or UnauthorizedAccessException) { log = "(не удалось записать)"; }
        }
        MessageBox.Show($"Метр не смог работать дальше:\n\n{error?.GetBaseException().Message}\n\nПодробности: {log}",
            "Raven 2 DPS Meter", MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }
}
