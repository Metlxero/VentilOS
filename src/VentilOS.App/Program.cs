using Avalonia;
using VentilOS.Core;

namespace VentilOS.App;

public static class Program
{
    public const string TrayArgument = "--bandeja";
    private const string SimulatorArgument = "--simulador";

    private static EventWaitHandle? _open, _quit;

    /// <summary>
    /// Atiende a otra copia del programa que pide abrir la ventana, y al instalador que pide cerrar antes de
    /// cambiar los archivos. Se llama con la aplicación ya lista: lo pedido durante el arranque queda en espera.
    /// </summary>
    public static void Listen(Action open, Action quit)
    {
        if (_open is null || _quit is null) return;
        ThreadPool.RegisterWaitForSingleObject(_open, (_, _) => open(), null, Timeout.Infinite, false);
        ThreadPool.RegisterWaitForSingleObject(_quit, (_, _) => quit(), null, Timeout.Infinite, true);
    }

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

            (_open, _quit) = (open, quit);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
