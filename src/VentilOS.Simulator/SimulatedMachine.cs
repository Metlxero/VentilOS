using VentilOS.Core.Hardware;
using VentilOS.Core.Machine;

namespace VentilOS.Simulator;

/// <summary>Equipos ficticios. Sus valores no describen ningún hardware real.</summary>
public sealed record SimulatedMachine(
    MachineIdentity Identity, IReadOnlyList<SensorDescriptor> Sensors, IReadOnlyList<FanDescriptor> Fans) : IMachineIdentitySource
{
    public MachineIdentity Detect() => Identity;

    private static readonly SensorDescriptor[] CommonSensors =
    [
        new("cpu.package", "Procesador", SensorKind.Temperature, ComponentKind.Cpu, IsPrimary: true),
        new("cpu.core1", "Núcleo 1", SensorKind.Temperature, ComponentKind.Cpu),
        new("cpu.core2", "Núcleo 2", SensorKind.Temperature, ComponentKind.Cpu),
        new("disk", "Disco", SensorKind.Temperature, ComponentKind.Storage, IsPrimary: true),
        new("cpu.load", "Uso del procesador", SensorKind.Load, ComponentKind.Cpu),
        new("cpu.power", "Consumo del procesador", SensorKind.Power, ComponentKind.Cpu),
    ];

    private static readonly SensorDescriptor Memory =
        new("ram", "Memoria RAM", SensorKind.Temperature, ComponentKind.Memory, IsPrimary: true);

    public static SimulatedMachine Desktop { get; } = new(
        new("VentilOS", "PC simulada", "Placa simulada", "SIM-1", FormFactor.Desktop),
        [
            .. CommonSensors, Memory,
            new("gpu", "Tarjeta gráfica", SensorKind.Temperature, ComponentKind.Gpu, IsPrimary: true),
        ],
        [
            new("cpu.fan", "Ventilador del procesador", FanKind.Fan, true, true, true, 20),
            new("case.fan", "Ventilador del gabinete", FanKind.Fan, true, true, true, 25),
            new("pump", "Bomba", FanKind.Pump, true, true, true, 40),
        ]);

    /// <summary>Laptop con control e informe solo en porcentaje, como algunos perfiles del catálogo.</summary>
    public static SimulatedMachine Laptop { get; } = new(
        new("HP", "HP Laptop simulada", "Placa simulada", "SIM-1", FormFactor.Laptop),
        CommonSensors,
        [new("cpu.fan", "Ventilador", FanKind.Fan, true, true, false, 25)]);

    /// <summary>Laptop sin método de control conocido.</summary>
    public static SimulatedMachine LockedLaptop { get; } = new(
        new("Marca", "Laptop sin perfil", "Placa simulada", "SIM-1", FormFactor.Laptop),
        [.. CommonSensors, Memory],
        [new("cpu.fan", "Ventilador", FanKind.Fan, false, false, true, 25)]);
}
