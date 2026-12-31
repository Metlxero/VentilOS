using LibreHardwareMonitor.Hardware;
using System.Runtime.Versioning;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;
using VentilOS.Core.Safety;

namespace VentilOS.Windows;

/// <summary>
/// Equipo real. <see cref="Refresh"/> consulta los sensores y <see cref="Read"/> entrega la última consulta.
/// Los cambios de velocidad pasan siempre por <see cref="GuardedFans"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsHardware : IHardwareProvider, IDisposable
{
    // Consultar un disco más seguido puede impedir que descanse.
    private static readonly TimeSpan StorageEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan VendorEvery = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan DriverCheckEvery = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan ConflictsEvery = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StorageLimit = TimeSpan.FromMinutes(2);
    /// <summary>Sin medir el ventilador, una velocidad que casi cualquiera mantiene girando.</summary>
    private const double BoardFloor = 30;

    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private readonly string _version;
    private readonly BoardFans _board = new(isGpu: false), _gpu = new(isGpu: true);
    private readonly GuardedFans _guard;
    private readonly bool _isHp;
    private readonly HashSet<string> _seenSpinning = [];
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _errors = [];

    private HardwareSnapshot? _snapshot;
    private Task? _storageTask;
    private DateTimeOffset _storageStarted;
    private IReadOnlyList<string> _conflicts = [];
    private DateTimeOffset _conflictsChecked;

    private Computer? _computer;
    private string? _driver;
    private DateTimeOffset _driverChecked;
    private Task<IReadOnlyList<HpRow>?>? _hpTask;
    private IReadOnlyList<HpRow>? _hpRows;
    private DateTimeOffset _hpStarted;
    private DateTimeOffset _hpReceived;

    /// <param name="known">Ventiladores que ya se controlaban: se muestran aunque ahora estén detenidos.</param>
    /// <param name="beforeWrite">Se llama antes de cada cambio. Si falla, el cambio no se hace.</param>
    public WindowsHardware(string version, IEnumerable<string> known, Action? beforeWrite = null, TimeProvider? clock = null)
    {
        (_version, _clock) = (version, clock ?? TimeProvider.System);
        _seenSpinning.UnionWith(known);
        Machine = new WindowsMachine().Detect();
        _isHp = Vendors.Normalize(Machine.Manufacturer) == "HP";
        _guard = new GuardedFans(id => _board.Has(id) ? _board : _gpu.Has(id) ? _gpu : null, new OwnershipLog(), beforeWrite);
    }

    public string Name => "Windows";
    public MachineIdentity Machine { get; }
    public HardwareReport? Report { get; private set; }
    public IReadOnlyList<SensorDescriptor> Sensors { get; private set; } = [];
    public IReadOnlyList<FanDescriptor> Fans { get; private set; } = [];

    /// <summary>Va a tardar: volver a detectar los componentes puede llevar varios segundos.</summary>
    public event Action? Detecting;

    public HardwareSnapshot Read()
    {
        lock (_gate) return _snapshot ?? throw new IOException("Todavía no hay lecturas.");
    }

    public void SetFanPercent(string fanId, double percent)
    {
        lock (_gate) _guard.Set(fanId, percent);
    }

    public void RestoreAutomatic(string fanId)
    {
        lock (_gate) _guard.Restore(fanId);
    }

    /// <summary>Consulta todo el equipo.</summary>
    /// <returns>Verdadero si cambiaron los componentes y hay que volver a empezar el control.</returns>
    public bool Refresh()
    {
        lock (_gate)
        {
            try
            {
                return ReadAll();
            }
            catch
            {
                // Una lectura vieja no debe pasar por nueva.
                _snapshot = null;
                throw;
            }
        }
    }

    /// <summary>Pone a salvo los ventiladores que dejó en manual un proceso que se cerró de golpe.</summary>
    public void Recover()
    {
        lock (_gate)
        {
            var left = new OwnershipLog().Read();
            if (left.Count == 0) return;
            // Se muestran aunque estén detenidos: justo entonces hace falta ponerlos a salvo.
            _seenSpinning.UnionWith(left);
            ReadAll();
        }
    }

    private bool ReadAll()
    {
        var now = _clock.GetUtcNow();
        Open(now);
        var hardware = AllHardware().ToArray();
        foreach (var item in hardware) Update(item);
        UpdateStorage(hardware, now);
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
            if (raw.Device == DeviceKind.Storage && (value == 0 || now - _storageStarted > StorageLimit)) value = null;
            readings[sensor.Id] = new SensorReading(value, now);
        }

        var fans = new List<FanDescriptor>();
        var speeds = new Dictionary<string, FanReading>();
        Dictionary<string, IControl> board = [], gpu = [];
        foreach (var (raw, sensor) in live.Where(l => l.Raw.Kind == ReadingKind.Fan).DistinctBy(l => l.Raw.Id))
        {
            var rpm = Finite(sensor.Value);
            if (rpm > 0) _seenSpinning.Add(raw.Id);
            var isGpu = raw.Device == DeviceKind.Gpu;
            // Una placa anuncia conectores vacíos: solo cuentan los que han girado alguna vez.
            if (!isGpu && !_seenSpinning.Contains(raw.Id)) continue;
            var paired = SensorMap.ControlFor(raw, live.Select(l => l.Raw)) is { } match ? byId[match.Id] : null;
            if (paired?.Control is { } control) (isGpu ? gpu : board)[raw.Id] = control;
            var canControl = paired?.Control is not null;
            fans.Add(new FanDescriptor(raw.Id, isGpu ? "Ventilador de la tarjeta gráfica" : raw.Name,
                raw.Name.Contains("Pump", StringComparison.OrdinalIgnoreCase) ? FanKind.Pump : FanKind.Fan,
                IsControllable: canControl, CanRestore: canControl, ReportsRpm: true,
                MinimumSafePercent: isGpu ? Math.Max(BoardFloor, paired?.Control?.MinSoftwareValue ?? 0) : BoardFloor,
                NeedsTest: canControl && !isGpu));
            speeds[raw.Id] = new FanReading(rpm, Finite(paired?.Value));
        }

        _board.Use(board);
        _gpu.Use(gpu);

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

        var support = new ModelCatalog([]).Evaluate(Machine, hasDesktopController: board.Count + gpu.Count > 0);
        if (now - _conflictsChecked > ConflictsEvery) (_conflicts, _conflictsChecked) = (Conflicts.Find(), now);
        var structure = Report is null || !sensors.SequenceEqual(Sensors) || !fans.SequenceEqual(Fans) || Report.DriverInstalled != _driver is not null;
        (Sensors, Fans, _snapshot) = (sensors, fans, new HardwareSnapshot(now, readings, speeds));
        if (structure) _guard.Recover();
        if (structure || Report!.NeedsRestart != _guard.NeedsRestart || !Report.Conflicts.SequenceEqual(_conflicts))
            Report = new HardwareReport(_version, Machine, _driver is not null, support, null, sensors, fans, _guard.NeedsRestart, _conflicts,
                Notes(hardware, live.Select(l => l.Raw), sensors));
        return structure;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            // Cerrar la librería restaura el modo que ella recuerda. Tras un cierre inesperado ese modo es
            // el valor manual anterior: es mejor no cerrarla y dejar el ventilador al 100 %.
            if (!_guard.NeedsRestart) _computer?.Close();
            _computer = null;
        }
    }

    private void Open(DateTimeOffset now)
    {
        if (_computer is not null && now - _driverChecked < DriverCheckEvery) return;
        _driverChecked = now;
        var driver = WindowsMachine.DriverVersion();
        if (_computer is not null && driver == _driver) return;

        // Primera vez, o PawnIO se acaba de instalar o quitar.
        Detecting?.Invoke();
        // Antes de cerrarla, los ventiladores vuelven a automático mientras aún se conoce su modo original.
        foreach (var fan in Fans.Where(f => _guard.IsOwned(f.Id))) _guard.Restore(fan.Id);
        if (!_guard.NeedsRestart) _computer?.Close();
        _storageTask = null;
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

    private void Update(IHardware hardware)
    {
        if (hardware.HardwareType == HardwareType.Storage) return;
        Try(hardware);
    }

    /// <summary>Un disco dormido tarda segundos en responder: se consulta aparte para no frenar el control.</summary>
    private void UpdateStorage(IHardware[] hardware, DateTimeOffset now)
    {
        if (_storageTask is { IsCompleted: false } || (_storageTask is not null && now - _storageStarted < StorageEvery)) return;
        var disks = hardware.Where(h => h.HardwareType == HardwareType.Storage).ToArray();
        _storageStarted = now;
        _storageTask = Task.Run(() =>
        {
            foreach (var disk in disks) Try(disk);
        });
    }

    private void Try(IHardware hardware)
    {
        try
        {
            hardware.Update();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Un dispositivo que falla no debe impedir leer los demás.
            _errors[hardware.Identifier.ToString()] = e.GetType().Name;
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
            .. raw.Where(r => r.Kind == ReadingKind.Control).Select(r => $"Control: {r.Device}, {r.Index}, {r.Name}"),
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
