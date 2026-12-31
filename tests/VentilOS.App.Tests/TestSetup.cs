using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.App.Views;
using VentilOS.Simulator;

[assembly: AvaloniaTestApplication(typeof(VentilOS.App.Tests.TestSetup))]
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace VentilOS.App.Tests;

public static class TestSetup
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

public sealed class FakeDesktop : IDesktop
{
    public VentilOS.Core.Automation.Surroundings Now { get; set; } = new(new HashSet<string>(), null, new TimeOnly(12, 0));
    public VentilOS.Core.Automation.Surroundings Look(bool withPrograms) => Now;
}

/// <summary>La aplicación completa en una ventana sin pantalla.</summary>
public sealed class Stage : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ventilos-app-").FullName;

    public Stage(SimulatedMachine? machine = null, bool allow = true, string language = "es", bool dark = false, int width = 960, int height = 720, string accent = "#0067C0")
    {
        Texts.Use(language);
        Palette.Apply(Application.Current!, Avalonia.Media.Color.Parse(accent));
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Service = new ControlService(Path.Combine(_folder, "config.json"), machine);
        if (allow)
        {
            Service.CompleteSetup(allow: true);
            while (Service.UntestedFan is { } fan) Service.SetSetup(fan.Id, f => f with { IsTested = true });
        }

        (Shell, Window) = Open(width, height);
    }

    /// <summary>Con el equipo real en lugar del simulador.</summary>
    public Stage(VentilOS.Core.Ipc.FeedClient feed, IWindowsSetup setup)
    {
        Texts.Use("es");
        Service = new ControlService(Path.Combine(_folder, "config.json"), feed, setup);
        (Shell, Window) = Open(960, 1000);
    }

    private (ShellViewModel, Window) Open(int width, int height)
    {
        Companion = new Companion(Service, _folder, Desktop);
        var shell = new ShellViewModel(Service, _ => { }, _ => { }, Companion);
        var window = new MainWindow { Width = width, Height = height, Content = new ShellView(), DataContext = shell };
        window.Show();
        Settle();
        return (shell, window);
    }

    public ControlService Service { get; }
    public Companion Companion { get; private set; } = null!;
    public FakeDesktop Desktop { get; } = new();
    public ShellViewModel Shell { get; }
    public Window Window { get; }

    public Stage Run(int seconds)
    {
        for (var i = 0; i < seconds; i++) Service.Advance(TimeSpan.FromSeconds(1));
        Settle();
        return this;
    }

    public Stage Go(Section section)
    {
        Shell.Page = section;
        Settle();
        return this;
    }

    public void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Guarda una imagen si se definió VENTILOS_SHOTS. Sirve para revisar el diseño.</summary>
    public Stage Shot(string name)
    {
        Settle();
        // Las transiciones necesitan unos cuadros para terminar.
        for (var i = 0; i < 20; i++)
        {
            Thread.Sleep(10);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        var frame = Window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("VENTILOS_SHOTS") is { Length: > 0 } folder)
            frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        return this;
    }

    public void Dispose()
    {
        Window.Close();
        Shell.Dispose();
        Companion.Dispose();
        Service.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
