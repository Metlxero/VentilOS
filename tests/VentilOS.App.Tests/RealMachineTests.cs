using System.IO.Pipes;
using Avalonia.Headless.XUnit;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;

namespace VentilOS.App.Tests;

/// <summary>La aplicación conectada a un servicio de mentira, por el mismo canal que usará en Windows.</summary>
public class RealMachineTests
{
    private sealed class FakeSetup(SetupResult result) : IWindowsSetup
    {
        public int Activations { get; private set; }
        public Task<SetupResult> ActivateAsync() { Activations++; return Task.FromResult(result); }
        public Task<SetupResult> RemoveAsync() => Task.FromResult(result);
        public bool StartsWithWindows { get; set; }
    }

    private static HardwareReport Report(bool driver = true) => new("0.1.0",
        new("Hewlett-Packard", "HP ProBook de prueba", "1234", "68SRR", FormFactor.Laptop), driver,
        [
            new("cpu", "Procesador", SensorKind.Temperature, ComponentKind.Cpu, true),
            new("c1", "Procesador, núcleo 1", SensorKind.Temperature, ComponentKind.Cpu),
            new("disk", "Disco", SensorKind.Temperature, ComponentKind.Storage, true),
        ],
        [new("hp/fan/0", "Ventilador", FanKind.Fan, false, false, true, 0)], ["PawnIO: 2.2.0"]);

    private static HardwareSnapshot Snapshot(double? cpu)
    {
        var now = DateTimeOffset.UtcNow;
        return new(now, new Dictionary<string, SensorReading> { ["cpu"] = new(cpu, now), ["c1"] = new(cpu, now), ["disk"] = new(38, now) },
            new Dictionary<string, FanReading> { ["hp/fan/0"] = new(2450, null) });
    }

    private static void Until(Stage stage, Func<bool> condition, Action? each = null)
    {
        for (var i = 0; i < 300 && !condition(); i++)
        {
            each?.Invoke();
            Thread.Sleep(10);
            stage.Run(1);
        }

        Assert.True(condition());
    }

    [AvaloniaFact]
    public void Real_readings_are_shown_without_any_control()
    {
        var name = "ventilos-app-" + Guid.NewGuid().ToString("N")[..8];
        var setup = new FakeSetup(SetupResult.Declined);
        using var stage = new Stage(new FeedClient(name, TimeSpan.FromMilliseconds(100)), setup);
        Until(stage, () => stage.Service.Link == FeedStatus.Unavailable);

        // Sin servicio: se explica cómo activarlo y no se muestra la barra del simulador.
        var home = Assert.IsType<HomeViewModel>(stage.Shell.Content);
        Assert.True(home.ShowActivate);
        Assert.False(stage.Shell.HasSimulator);
        home.ActivateCommand.Execute(null);
        Assert.Equal(1, setup.Activations);
        Assert.Equal(Texts.Get("home.activate.declined"), home.ActivateProblem);
        stage.Shot("13-activar");

        using var stop = new CancellationTokenSource();
        var server = new FeedServer(() => new NamedPipeServerStream(name, PipeDirection.Out, FeedServer.MaximumClients,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous));
        var running = Task.Run(() => server.RunAsync(stop.Token));
        server.Publish(Report(driver: false));
        Until(stage, () => stage.Service.Link == FeedStatus.Connected, () => server.Publish(Snapshot(null)));

        // Reconoce el modelo antes de seguir.
        var welcome = Assert.IsType<WelcomeViewModel>(stage.Shell.Content);
        Assert.False(welcome.CanControl);
        Assert.Contains("HP ProBook de prueba", welcome.Machine);
        stage.Shot("14-bienvenida-hp");
        welcome.LookCommand.Execute(null);
        stage.Run(1);
        home = Assert.IsType<HomeViewModel>(stage.Shell.Content);
        Assert.True(home.ShowDriver);
        Assert.False(home.ShowKeys || home.ShowPermission);
        stage.Shot("15-falta-pawnio");

        server.Publish(Report());
        Until(stage, () => (stage.Shell.Content as HomeViewModel)?.Temperatures[0].Value == "47 °C", () => server.Publish(Snapshot(47)));
        home = (HomeViewModel)stage.Shell.Content!;
        Assert.False(home.ShowDriver);
        Assert.Equal(Texts.Get("home.rpm"), home.BigUnit);
        Assert.Equal(Texts.Get("fan.turning"), home.Pace);
        Assert.True(home.Speed > 0);
        stage.Shot("16-hp-leyendo").Go(Section.Details).Shot("17-hp-detalles").Go(Section.Settings).Shot("18-hp-ajustes");

        var settings = Assert.IsType<SettingsViewModel>(stage.Shell.Content);
        settings.StartsWithWindows = true;
        Assert.True(setup.StartsWithWindows);
        var report = settings.CreateReport()!;
        Assert.Contains("Modelo: HP ProBook de prueba", report);
        Assert.Contains("2450 RPM", report);

        // El servicio se detiene: los datos viejos no se quedan en pantalla.
        stop.Cancel();
        Assert.True(running.Wait(TimeSpan.FromSeconds(5)));
        stage.Go(Section.Home);
        Until(stage, () => stage.Service.Link != FeedStatus.Connected);
        Assert.Null(Assert.IsType<HomeViewModel>(stage.Shell.Content).BigNumber);
        Assert.True(stage.Service.Config.SetupCompleted);
    }
}
