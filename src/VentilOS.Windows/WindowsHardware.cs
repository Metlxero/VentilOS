using LibreHardwareMonitor.Hardware;
using System.Runtime.Versioning;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;

namespace VentilOS.Windows;

/// <summary>
/// Sensores reales, solo lectura. No contiene ninguna llamada que cambie la velocidad de un ventilador:
/// una prueba automática lo comprueba en el archivo compilado.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsHardware : IDisposable
{
    // Consultar un disco más seguido puede impedir que descanse.
    private static readonly TimeSpan StorageEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan VendorEvery = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan DriverCheckEvery = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _clock;
    private readonly bool _isHp;
    private readonly HashSet<string> _seenSpinning = [];
    private readonly Dictionary<string, DateTimeOffset> _updated = [];
    private readonly Dictionary<string, string> _errors = [];

    private Computer? _computer;
    private string? _driver;
    private DateTimeOffset _driverChecked;
    private Task<IReadOnlyList<HpRow>?>? _hpTask;
    private IReadOnlyList<HpRow>? _hpRows;
    private DateTimeOffset _hpStarted;
    private DateTimeOffset _hpReceived;

    public WindowsHardware(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        Machine = new WindowsMachine().Detect();
        _isHp = Vendors.Normalize(Machine.Manufacturer) == "HP";
    }

    public MachineIdentity Machine { get; }

    /// <summary>Lee todo. El informe solo cambia si aparecen o desaparecen sensores.</summary>
    public (HardwareReport Report, HardwareSnapshot Snapshot) Read(string serviceVersion)
    {
        var now = _clock.GetUtcNow();
        Open(now);
        var hardware = AllHardware().ToArray();
        foreach (var item in hardware) Update(item, now);
        ReadHp(now);

        var live = hardware.SelectMany(h => h.Sensors.Select(s => (Raw: Describe(h, s), Sensor: s))).ToArray();
        var byId = live.GroupBy(l => l.Raw.Id).ToDictionary(g => g.Key, g => g.First().Sensor);
        var mapped = SensorMap.Sensors([.. live.Select(l => l.Raw).DistinctBy(r => r.Id)]);

        var sensors = new List<SensorDescriptor>();
        var readings = new Dictionary<string, SensorReading>();
        foreach (var (raw, sensor) in mapped)
        {
            sensors.Add(sensor);
            var value = Finite(byId[raw.Id].Value);
            // La librería devuelve 0 cuando el disco no informa su temperatura.
            if (raw.Device == DeviceKind.Storage && value == 0) value = null;
            readings[sensor.Id] = new SensorReading(value, now);
        }

        var fans = new List<FanDescriptor>();
        var speeds = new Dictionary<string, FanReading>();
        foreach (var (raw, sensor) in live.Where(l => l.Raw.Kind == ReadingKind.Fan).DistinctBy(l => l.Raw.Id))
        {
            var rpm = Finite(sensor.Value);
            if (rpm > 0) _seenSpinning.Add(raw.Id);
            // Una placa anuncia conectores vacíos: solo cuentan los que han girado alguna vez.
            if (raw.Device != DeviceKind.Gpu && !_seenSpinning.Contains(raw.Id)) continue;
            var percent = live.FirstOrDefault(l => l.Raw.Kind == ReadingKind.Control && l.Raw.HardwareId == raw.HardwareId && l.Raw.Index == raw.Index).Sensor?.Value;
            fans.Add(new FanDescriptor(raw.Id, raw.Device == DeviceKind.Gpu ? "Ventilador de la tarjeta gráfica" : raw.Name, FanKind.Fan,
                IsControllable: false, CanRestore: false, ReportsRpm: true, MinimumSafePercent: 0));
            speeds[raw.Id] = new FanReading(rpm, Finite(percent));
        }

        if (_hpRows is { } rows)
        {
            foreach (var (sensor, value) in HpSensors.Temperatures(rows))
            {
                sensors.Add(sensor);
                readings[sensor.Id] = new SensorReading(value, _hpReceived);
            }

            foreach (var (fan, rpm) in HpSensors.Fans(rows))
            {
                fans.Add(fan);
                // Si WMI deja de responder, la última velocidad ya no vale.
                speeds[fan.Id] = new FanReading(now - _hpReceived < 4 * VendorEvery ? rpm : null, null);
            }
        }

        var report = new HardwareReport(serviceVersion, Machine, _driver is not null, sensors, fans, Notes(hardware, live.Select(l => l.Raw), sensors));
        return (report, new HardwareSnapshot(now, readings, speeds));
    }

    public void Dispose() => _computer?.Close();

    private void Open(DateTimeOffset now)
    {
        if (_computer is not null && now - _driverChecked < DriverCheckEvery) return;
        _driverChecked = now;
        var driver = WindowsMachine.DriverVersion();
        if (_computer is not null && driver == _driver) return;

        // Primera vez, o PawnIO se acaba de instalar o quitar.
        _computer?.Close();
        _driver = driver;
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsStorageEnabled = true,
            // En laptops, buscar el chip de una placa de escritorio no aporta y es tocar puertos sin necesidad.
            IsMotherboardEnabled = Machine.FormFactor == FormFactor.Desktop,
            // Los controladores USB exigen enviarles órdenes para leerlos: quedan fuera.
            IsControllerEnabled = false,
            IsPsuEnabled = false,
            IsNetworkEnabled = false,
            IsBatteryEnabled = false,
            IsPowerMonitorEnabled = false,
        };
        _computer.Open();
    }

    private IEnumerable<IHardware> AllHardware()
    {
        foreach (var hardware in _computer!.Hardware.ToArray())
        {
            yield return hardware;
            foreach (var sub in hardware.SubHardware) yield return sub;
        }
    }

    private void Update(IHardware hardware, DateTimeOffset now)
    {
        var id = hardware.Identifier.ToString();
        if (hardware.HardwareType == HardwareType.Storage)
        {
            if (_updated.TryGetValue(id, out var last) && now - last < StorageEvery) return;
            _updated[id] = now;
        }

        try
        {
            hardware.Update();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Un dispositivo que falla no debe impedir leer los demás.
            _errors[id] = e.GetType().Name;
        }
    }

    /// <summary>WMI puede tardar segundos: se consulta aparte y se usa la última respuesta.</summary>
    private void ReadHp(DateTimeOffset now)
    {
        if (!_isHp) return;
        if (_hpTask is { IsCompleted: true } done)
        {
            if (done.IsCompletedSuccessfully && done.Result is { } rows) (_hpRows, _hpReceived) = (rows, _hpStarted);
            _hpTask = null;
        }

        if (_hpTask is not null || now - _hpStarted < VendorEvery) return;
        _hpStarted = now;
        _hpTask = Task.Run(HpSensors.Read);
    }

    private IReadOnlyList<string> Notes(IHardware[] hardware, IEnumerable<RawSensor> raw, List<SensorDescriptor> used)
    {
        var shown = used.Select(s => s.Id).ToHashSet();
        return
        [
            $"PawnIO: {_driver ?? "no instalado"}",
            .. hardware.Select(h => $"Componente: {h.HardwareType}, {h.Name}"),
            .. _errors.Select(e => $"Error al leer {e.Key}: {e.Value}"),
            .. raw.Where(r => r.Kind is ReadingKind.Temperature or ReadingKind.Fan && !shown.Contains(r.Id))
                .Select(r => $"No mostrado: {r.Device}, {r.Kind}, {r.Name}"),
            .. _isHp ? _hpRows is null ? ["HP WMI: sin datos"] : _hpRows.Select(r =>
                $"HP WMI: {r.Name}, tipo {r.SensorType}, estado {r.Status}, unidad {r.Units}, factor {r.Modifier}, valor {r.Reading}") : [],
        ];
    }

    private static RawSensor Describe(IHardware hardware, ISensor sensor) => new(Device(hardware.HardwareType), hardware.Identifier.ToString(),
        hardware.Name, Reading(sensor.SensorType), sensor.Index, sensor.Name, sensor.Identifier.ToString());

    private static DeviceKind Device(HardwareType type) => type switch
    {
        HardwareType.Cpu => DeviceKind.Cpu,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => DeviceKind.Gpu,
        HardwareType.Memory => DeviceKind.Memory,
        HardwareType.Storage => DeviceKind.Storage,
        HardwareType.SuperIO or HardwareType.EmbeddedController => DeviceKind.Board,
        _ => DeviceKind.Other,
    };

    private static ReadingKind Reading(SensorType type) => type switch
    {
        SensorType.Temperature => ReadingKind.Temperature,
        SensorType.Load => ReadingKind.Load,
        SensorType.Fan => ReadingKind.Fan,
        SensorType.Control => ReadingKind.Control,
        _ => ReadingKind.Other,
    };

    private static double? Finite(float? value) => value is { } v && float.IsFinite(v) ? v : null;
}
