using VentilOS.Core;
using VentilOS.Core.Control;
using VentilOS.Core.Machine;
using VentilOS.Simulator;

// Demostración en consola con hardware simulado. No toca ningún ventilador real.
var catalog = new ModelCatalog([new(SimulatedMachine.Laptop.Identity.Model, "Simulador", "Simulador", ProfileTrust.Untested, true)]);

Console.WriteLine($"{AppInfo.Name}: demostración con datos simulados\n\nReconocimiento del equipo");
foreach (var machine in new[] { SimulatedMachine.Desktop, SimulatedMachine.Laptop, SimulatedMachine.LockedLaptop })
{
    var report = catalog.Evaluate(machine.Detect(), hasDesktopController: machine.Fans.Any(f => f.IsControllable));
    var kind = report.Machine.FormFactor == FormFactor.Laptop ? "laptop" : "PC";
    var level = report.Level == SupportLevel.ControlAvailable ? "control disponible" : "solo lectura";
    Console.WriteLine($"  {report.Machine.Model} ({kind}): {level}");
}

var clock = new SimulatedClock();
var hardware = new SimulatedHardware(SimulatedMachine.Desktop, clock);
using var engine = new FanEngine(hardware, clock);
foreach (var fan in hardware.Fans) engine.EnableControl(fan.Id);
var profiles = BuiltInProfiles.Create(hardware.Sensors, hardware.Fans).ToDictionary(p => p.Id);

Show("Perfil Silencio, en reposo", () => engine.ApplyProfile(profiles[BuiltInProfiles.SilentId]), 120);
Show("Perfil Silencio, uso al 80 %", () => hardware.Load = 80, 120);
Show("Perfil Máximo", () => engine.ApplyProfile(profiles[BuiltInProfiles.MaximumId]), 60);
Show("Mínimo seguro sin confirmar (a los 5 s)", () =>
{
    hardware.Load = 10;
    engine.Propose("cpu.fan", new FixedSetting(0));
}, 5);
Show("El mismo cambio, a los 16 s: se revirtió", () => { }, 11);
Show("Procesador a 95 °C: protección crítica", () =>
{
    engine.ApplyProfile(profiles[BuiltInProfiles.SilentId]);
    hardware.SetSensor("cpu.package", 95);
}, 2);
Show("Sensor perdido: control al BIOS", () =>
{
    hardware.SetSensor("cpu.package", 50);
    engine.Tick();
    hardware.RemoveSensor("cpu.package");
}, 2);

void Show(string title, Action change, int seconds)
{
    change();
    var state = engine.Tick();
    for (var i = 0; i < seconds; i++)
    {
        clock.Advance(TimeSpan.FromSeconds(1));
        state = engine.Tick();
    }

    Console.WriteLine($"\n{title}");
    Console.WriteLine("  " + string.Join("   ", state.Sensors
        .Where(s => s.Sensor.IsPrimary)
        .Select(s => $"{s.Sensor.Name}: {(s.Value is { } v ? $"{v:0} °C" : "sin dato")}")));
    foreach (var fan in state.Fans)
        Console.WriteLine($"  {fan.Fan.Name,-26} {fan.Rpm,5:0} RPM  {fan.Percent,4:0} %  {Describe(fan.State)}");
}

static string Describe(FanControlState state) => state switch
{
    FanControlState.ReadOnly => "solo lectura",
    FanControlState.Firmware => "automático",
    FanControlState.Controlled => "controlado",
    FanControlState.AwaitingConfirmation => "esperando confirmación",
    FanControlState.SafeMode => "modo seguro",
    FanControlState.Critical => "protección crítica",
    _ => "con fallo",
};
