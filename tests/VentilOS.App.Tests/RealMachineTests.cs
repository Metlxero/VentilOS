using System.IO.Pipes;
using Avalonia.Headless.XUnit;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;
using VentilOS.Core.Safety;
using VentilOS.Simulator;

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
        new ModelCatalog([]).Evaluate(new("Hewlett-Packard", "HP ProBook de prueba", "1234", "68SRR", FormFactor.Laptop)), null,
        [
            new("cpu", "Procesador", SensorKind.Temperature, ComponentKind.Cpu, true),
            new("c1", "Procesador, núcleo 1", SensorKind.Temperature, ComponentKind.Cpu),
            new("disk", "Disco", SensorKind.Temperature, ComponentKind.Storage, true),
        ],
        [new("hp/fan/0", "Ventilador", FanKind.Fan, false, false, true, 0)], false, [], ["PawnIO: 2.2.0"]);

    private static ControlState Snapshot(double? cpu)
    {
        var report = Report();
        var engine = new EngineState(DateTimeOffset.UtcNow,
            [.. report.Sensors.Select(x => new SensorStatus(x, x.Id == "disk" ? 38 : cpu,
                cpu is null && x.Id != "disk" ? SensorHealth.Missing : SensorHealth.Healthy, cpu is { } v ? new SensorStatistics(v, v, v) : null))],
            [new FanStatus(report.Fans[0], 2450, null, null, FanControlState.ReadOnly, false, null)], false, false);
        return new(engine, new ControlPlan(), new Dictionary<string, FanSetting>(), []);
    }

    private static NamedPipeServerStream Pipe(string name) =>
        new(name, PipeDirection.InOut, FeedServer.MaximumClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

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
        var server = new FeedServer(() => Pipe(name), _ => CommandResult.Accepted);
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

    /// <summary>De la bienvenida a las teclas en una laptop, con el control en otro proceso.</summary>
    [AvaloniaFact]
    public void Laptop_is_explained_tested_and_controlled_through_the_service()
    {
        var name = "ventilos-app-" + Guid.NewGuid().ToString("N")[..8];
        var clock = new SimulatedClock();
        var machine = SimulatedMachine.Laptop;
        var hardware = new SimulatedHardware(machine, clock);
        ControlPlan? saved = null;
        using var session = new ControlSession(hardware, clock, true, new ControlPlan { MachineFingerprint = machine.Identity.Fingerprint }, p => saved = p);
        FeedServer? server = null;
        server = new FeedServer(() => Pipe(name), command =>
        {
            var result = session.Execute(command);
            server!.Publish(session.State());
            return result;
        });
        using var stop = new CancellationTokenSource();
        var running = Task.Run(() => server.RunAsync(stop.Token));
        var support = new ModelCatalog([new(machine.Identity.Model, "a", "s", ProfileTrust.Untested, true)]).Evaluate(machine.Identity);
        server.Publish(new HardwareReport("0", machine.Identity, true, support, machine.Method, machine.Sensors, machine.Fans, false, [], []));
        server.Publish(session.State());
        void Second()
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            session.Tick();
            server.Publish(session.State());
        }

        using var stage = new Stage(new FeedClient(name, TimeSpan.FromMilliseconds(100)), new FakeSetup(SetupResult.Done));
        Until(stage, () => stage.Shell.Content is WelcomeViewModel { CanControl: true });
        ((WelcomeViewModel)stage.Shell.Content!).AllowCommand.Execute(null);
        stage.Run(1);

        // Antes del permiso se ve qué se va a escribir.
        var review = Assert.IsType<ReviewViewModel>(stage.Shell.Content);
        Assert.Contains(review.Writes, w => w.Target == "Registro 47" && w.Restore.Length > 0);
        stage.Shot("19-antes-de-controlar");
        Assert.Empty(hardware.Writes);
        review.AcceptCommand.Execute(null);
        Until(stage, () => saved is not null && stage.Shell.Content is HomeViewModel { ShowTest: true, ShowKeys: false });
        Assert.Empty(hardware.Writes);
        stage.Shot("20-comprobar");

        ((HomeViewModel)stage.Shell.Content!).Test!.StartCommand.Execute(null);
        Until(stage, () => stage.Shell.Content is HomeViewModel { Test.IsAsking: true }, Second);
        Assert.All(hardware.Writes, w => Assert.Equal(100, w.Percent));
        stage.Shot("21-pregunta");
        ((HomeViewModel)stage.Shell.Content!).Test!.YesCommand.Execute(null);
        Until(stage, () => stage.Shell.Content is HomeViewModel { ShowTest: false, ShowKeys: true }, Second);
        // La pantalla cambia al aceptar; el ventilador, en la lectura siguiente.
        Until(stage, () => !hardware.IsAutomatic("cpu.fan"), Second);

        ((HomeViewModel)stage.Shell.Content!).Keys.Single(k => k.Id == BuiltInProfiles.MaximumId).PressCommand.Execute(null);
        Until(stage, () => saved!.Profile.Id == BuiltInProfiles.MaximumId && hardware.PercentOf("cpu.fan") == 100, Second);
        Until(stage, () => stage.Service.Plan.Profile.Id == BuiltInProfiles.MaximumId);
        Assert.Equal(BuiltInProfiles.MaximumId, stage.Service.Config.ActiveProfileId);
        stop.Cancel();
        Assert.True(running.Wait(TimeSpan.FromSeconds(5)));
    }
}
