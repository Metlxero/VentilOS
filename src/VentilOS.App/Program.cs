using Avalonia;
using VentilOS.Core;

namespace VentilOS.App;

public static class Program
{
    public const string TrayArgument = "--bandeja";
    private const string SimulatorArgument = "--simulador";

    /// <summary>Otra copia del programa pidió abrir la ventana.</summary>
    public static event Action? OpenRequested;

    public static event Action? QuitRequested;

    [STAThread]
    public static void Main(string[] args)
    {
        App.UseSimulator = !OperatingSystem.IsWindows() || args.Contains(SimulatorArgument);
        App.StartInTray = args.Contains(TrayArgument);
        if (OperatingSystem.IsWindows() && !App.UseSimulator)
        {
            using var only = new Mutex(true, AppInfo.RunningMutex, out var first);
            using var open = new EventWaitHandle(false, EventResetMode.AutoReset, AppInfo.OpenSignal);
            using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, AppInfo.QuitSignal);
            if (!first)
            {
                open.Set();
                return;
            }

            var waiting = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => OpenRequested?.Invoke(), null, Timeout.Infinite, false);
            // El instalador pide cerrar antes de cambiar los archivos.
            var leaving = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => QuitRequested?.Invoke(), null, Timeout.Infinite, true);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            waiting.Unregister(null);
            leaving.Unregister(null);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
