using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Laptops;
using VentilOS.Core.Machine;

namespace VentilOS.Simulator;

/// <summary>Equipos ficticios. Sus valores no describen ningún hardware real.</summary>
public sealed record SimulatedMachine(
    MachineIdentity Identity, IReadOnlyList<SensorDescriptor> Sensors, IReadOnlyList<FanDescriptor> Fans) : IMachineIdentitySource
{
    /// <summary>Cómo se controlaría. Solo las laptops del catálogo tienen que explicarlo.</summary>
    public ControlMethod? Method { get; init; }

    public MachineIdentity Detect() => Identity;

    private static readonly SensorDescriptor[] CommonSensors =
    [
        new("cpu.package", "Procesador", SensorKind.Temperature, ComponentKind.Cpu, IsPrimary: true),
        new("cpu.core1", "Procesador, núcleo 1", SensorKind.Temperature, ComponentKind.Cpu),
        new("cpu.core2", "Procesador, núcleo 2", SensorKind.Temperature, ComponentKind.Cpu),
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
        [new("cpu.fan", "Ventilador", FanKind.Fan, true, true, false, 25, NeedsTest: true)])
    {
        Method = new("Perfil simulado", "Simulador", "Simulador",
        [
            new("Registro 47", "88 a 48", "Velocidad del ventilador", "Escribe 255"),
            new("Registro 34", "1", "El perfil no explica para qué sirve", "Escribe 0"),
        ]),
    };

    /// <summary>Laptop que solo cambia entre los modos del fabricante, ya comprobada.</summary>
    public static SimulatedMachine ModesLaptop { get; } = new(
        new("LENOVO", "Laptop simulada con modos", "Placa simulada", "SIM-1", FormFactor.Laptop),
        CommonSensors,
        [new(LenovoModes.FanId, "Ventilador", FanKind.Fan, true, true, true, 0, HasModes: true)])
    {
        Method = LenovoModes.Describe(),
    };

    /// <summary>La misma, en un modelo que nadie ha comprobado.</summary>
    public static SimulatedMachine UntestedModesLaptop { get; } = ModesLaptop with
    {
        Identity = ModesLaptop.Identity with { Model = "Laptop hermana con modos" },
        Fans = [ModesLaptop.Fans[0] with { NeedsTest = true, ReportsRpm = false }],
    };

    /// <summary>Laptop sin método de control conocido.</summary>
    public static SimulatedMachine LockedLaptop { get; } = new(
        new("Marca", "Laptop sin perfil", "Placa simulada", "SIM-1", FormFactor.Laptop),
        [.. CommonSensors, Memory],
        [new("cpu.fan", "Ventilador", FanKind.Fan, false, false, true, 25)]);

    /// <summary>Nombres largos, muchos ventiladores y sensores sin dato, para poner a prueba la interfaz.</summary>
    public static SimulatedMachine WorstCase { get; } = new(
        new("Micro-Star International Co., Ltd.", "MAG B650 TOMAHAWK WIFI (MS-7D75) Edición Aniversario",
            "Placa simulada", "SIM-1", FormFactor.Desktop),
        [
            .. CommonSensors, Memory,
            new("gpu", "NVIDIA GeForce RTX 4070 Ti SUPER 16GB GAMING X SLIM", SensorKind.Temperature, ComponentKind.Gpu, IsPrimary: true),
            new("disk2", "Samsung SSD 990 PRO with Heatsink 4TB", SensorKind.Temperature, ComponentKind.Storage, IsPrimary: true),
            new("board.vrm", "Reguladores de voltaje de la placa base (VRM MOS)", SensorKind.Temperature, ComponentKind.Motherboard),
        ],
        [
            new("cpu.fan", "Ventilador", FanKind.Fan, true, true, true, 20),
            new("f2", "Ventilador del radiador superior, lado derecho", FanKind.Fan, true, true, true, 25),
            new("f3", "SYS_FAN_3", FanKind.Fan, true, true, true, 25),
            new("f4", "SYS_FAN_4", FanKind.Fan, true, false, true, 25),
            new("f5", "V", FanKind.Fan, false, false, false, 25),
            new("pump", "PUMP_SYS1", FanKind.Pump, true, true, true, 40),
        ]);

    /// <summary>Equipo que no informa nada.</summary>
    public static SimulatedMachine Empty { get; } = new(
        new("", "To Be Filled By O.E.M.", "", "", FormFactor.Unknown), [], []);
}
