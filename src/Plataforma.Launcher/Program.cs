using Avalonia;
using Plataforma.Launcher.Services;
using System.Diagnostics;
using System.Threading;
using Velopack;

namespace Plataforma.Launcher;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();

        using var mutex = new Mutex(
            initiallyOwned: false,
            LauncherInstanceCoordinator.MutexName,
            out _);

        var hasOwnership = false;
        try
        {
            hasOwnership = mutex.WaitOne(TimeSpan.Zero, exitContext: false);
        }
        catch (AbandonedMutexException)
        {
            hasOwnership = true;
        }

        if (!hasOwnership)
        {
            try
            {
                LauncherInstanceCoordinator.ForwardToRunningInstance(
                    LauncherProtocol.FindGameLaunchUri(args));
            }
            catch (IOException exception)
            {
                Trace.TraceError(
                    "Could not forward the launcher request to the running instance: {0}",
                    exception.GetType().Name);
            }
            catch (TimeoutException exception)
            {
                Trace.TraceError(
                    "Timed out forwarding the launcher request to the running instance: {0}",
                    exception.GetType().Name);
            }

            return;
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            if (hasOwnership)
            {
                try
                {
                    mutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
            }
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
