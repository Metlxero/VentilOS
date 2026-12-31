using Avalonia;

namespace VentilOS.App;

public static class Program
{
    public const string TrayArgument = "--bandeja";
    private const string SimulatorArgument = "--simulador";

    /// <summary>Otra copia del programa pidió abrir la ventana.</summary>
    public static event Action? OpenRequested;

    [STAThread]
    public static void Main(string[] args)
    {
        App.UseSimulator = !OperatingSystem.IsWindows() || args.Contains(SimulatorArgument);
        App.StartInTray = args.Contains(TrayArgument);
        if (OperatingSystem.IsWindows() && !App.UseSimulator)
        {
            using var only = new Mutex(true, @"Local\VentilOS.App", out var first);
            using var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\VentilOS.App.Abrir");
            if (!first)
            {
                open.Set();
                return;
            }

            var waiting = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => OpenRequested?.Invoke(), null, Timeout.Infinite, false);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            waiting.Unregister(null);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
