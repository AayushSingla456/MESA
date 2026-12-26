using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace MesaPos;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // UI-thread unhandled exceptions: log, show a message, keep the app alive.
        DispatcherUnhandledException += (_, args) =>
        {
            CrashLog.Write("DispatcherUnhandledException", args.Exception);
            MessageBox.Show(
                $"UI error (logged to crash.log):\n\n{args.Exception.Message}",
                "MESA POS — error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            args.Handled = true; // prevent the crash; the app stays usable
        };

        // Background / unobserved task exceptions: log them so nothing is lost.
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            CrashLog.Write("UnobservedTaskException", args.Exception);
            args.SetObserved();
        };

        // Last-resort process-level handler (non-UI threads).
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                CrashLog.Write("AppDomain.UnhandledException", ex);
        };

        base.OnStartup(e);
    }
}
