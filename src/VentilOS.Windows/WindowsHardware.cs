using LibreHardwareMonitor.Hardware;
using System.Runtime.Versioning;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Laptops;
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
    private const int MostModesTries = 5;
    private static readonly TimeSpan IdentifyAgain = TimeSpan.FromSeconds(30);
    /// <summary>Sin medir el ventilador, una velocidad que casi cualquiera mantiene girando.</summary>
    private const double BoardFloor = 30, LaptopFloor = 25;
    /// <summary>Zona, temperatura, velocidad leída y velocidad pedida en las HP con chip KBC1126 y parecidos.</summary>
    private static readonly string[] FanFields = ["CRZN", "TEMP", "FRDC", "FTGC"];

    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private readonly string _version;
    private readonly BoardFans _board = new(isGpu: false), _gpu = new(isGpu: true);
    private readonly GuardedFans _guard;
    private readonly bool _isHp;
    private LaptopCatalog _catalog;
    private EcBus? _bus;
    private EcFans? _laptop;
    private LenovoModes? _modes;
    private string? _modesNote;
    private LenovoFanSpeed? _speed;
    private Task<BatteryFacts?>? _battery;
    private string? _speedNote, _speedNoteShown;
    private int _modesTries;
    private readonly AcpiTable? _firmware;
    private SupportReport _support = null!;
    private bool _identified;
    private DateTimeOffset _nextTry;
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
    private Task<IReadOnlyList<string>>? _survey;
    private bool _surveyShown;
    private Task<IReadOnlyList<HpRow>?>? _hpTask;
    private IReadOnlyList<HpRow>? _hpRows;
    private DateTimeOffset _hpStarted;
    private DateTimeOffset _hpReceived;

    /// <param name="known">Ventiladores que ya se controlaban: se muestran aunque ahora estén detenidos.</param>
    /// <param name="beforeWrite">Se llama antes de cada cambio. Si falla, el cambio no se hace.</param>
    public WindowsHardware(string version, IEnumerable<string> known, LaptopCatalog catalog, Action? beforeWrite = null, TimeProvider? clock = null)
    {
        (_version, _clock, _catalog) = (version, clock ?? TimeProvider.System, catalog);
        _seenSpinning.UnionWith(known);
        Machine = new WindowsMachine().Detect();
        _isHp = Vendors.Normalize(Machine.Manufacturer) == "HP";
        _firmware = Machine.FormFactor == FormFactor.Laptop ? Firmware.ReadDsdt() : null;
        _guard = new GuardedFans(id => id == LenovoModes.FanId ? _modes : _laptop?.Has(id) == true ? _laptop : _board.Has(id) ? _board : _gpu.Has(id) ? _gpu : null, new OwnershipLog(), beforeWrite);
    }

    public string Name => "Windows";
    public MachineIdentity Machine { get; }

    /// <summary>Identifica el equipo y lo que se escribiría en él. Si cambia, los permisos anteriores no valen.</summary>
    public string PlanKey => _modes is not null ? $"{Machine.Fingerprint}-modos" : _laptop is null ? Machine.Fingerprint : $"{Machine.Fingerprint}-{LaptopCatalog.KeyOf(_laptop.Profile)}";

    public int CatalogVersion => _catalog.Version;

    /// <summary>Usa un catálogo más nuevo desde la próxima lectura.</summary>
    public void UseCatalog(LaptopCatalog catalog)
    {
        lock (_gate)
        {
            ReleaseOwned();
            (_catalog, _identified, _nextTry) = (catalog, false, default);
        }
    }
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

    public void SetFanMode(string fanId, FanMode mode)
    {
        lock (_gate) _guard.SetMode(fanId, mode);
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
        // Con otro perfil, o el mismo recién abierto, el control empieza de cero y los permisos se comparan otra vez.
        var identified = !_identified && now >= _nextTry;
        if (identified) Identify(now);
        PollLaptop(now);
        PollSpeed(now);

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

            var reported = HpSensors.Fans(rows);
            // Si hay tantos ventiladores en el perfil como en WMI, son los mismos y ya se muestran abajo.
            foreach (var (fan, rpm) in reported.Count == _laptop?.Profile.Fans.Count ? [] : reported)
            {
                fans.Add(fan);
                // Si WMI deja de responder, la última velocidad ya no vale.
                speeds[fan.Id] = new FanReading(now - _hpReceived < 4 * VendorEvery ? rpm : null, null);
            }
        }

        AddLaptopFans(fans, speeds, now);
        if (_modes is not null)
        {
            fans.Add(new FanDescriptor(LenovoModes.FanId, "Ventilador", FanKind.Fan, IsControllable: true, CanRestore: true, ReportsRpm: _speed is not null,
                MinimumSafePercent: 0, NeedsTest: !_modes.IsTested, HasModes: true));
            speeds[LenovoModes.FanId] = new FanReading(_speed?.Rpm, null, _modes.Mode);
        }

        var support = _support.Reason is SupportReason.NoDesktopController && board.Count + gpu.Count > 0
            ? _support with { Level = SupportLevel.ControlAvailable, Reason = SupportReason.DesktopController } : _support;
        if (now - _conflictsChecked > ConflictsEvery) (_conflicts, _conflictsChecked) = (Conflicts.Find(), now);
        var structure = identified || Report is null || !sensors.SequenceEqual(Sensors) || !fans.SequenceEqual(Fans) || Report.DriverInstalled != _driver is not null || Report.Support != support;
        (Sensors, Fans, _snapshot) = (sensors, fans, new HardwareSnapshot(now, readings, speeds));
        if (structure) _guard.Recover();
        StartSurvey(hardware);
        var surveyed = !_surveyShown && _survey is { IsCompleted: true };
        _surveyShown |= surveyed;
        var speedNews = _speedNote != _speedNoteShown;
        _speedNoteShown = _speedNote;
        if (structure || surveyed || speedNews || Report!.NeedsRestart != _guard.NeedsRestart || !Report.Conflicts.SequenceEqual(_conflicts))
            Report = new HardwareReport(_version, Machine, _driver is not null, support, _modes is not null ? LenovoModes.Describe() : _laptop?.Profile.Describe(_catalog.Source), sensors, fans, _guard.NeedsRestart, _conflicts,
                Notes(hardware, live.Select(l => l.Raw), sensors), _catalog.Version);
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
            _bus?.Dispose();
            _bus = null;
        }
    }

    private void ReleaseOwned()
    {
        foreach (var fan in Fans.Where(f => _guard.IsOwned(f.Id))) _guard.Restore(fan.Id);
    }

    /// <summary>Busca el perfil del modelo exacto y comprueba, solo leyendo, que encaja con el chip.</summary>
    private void Identify(DateTimeOffset now)
    {
        (_laptop, _modes, _speed, _battery, _speedNote) = (null, null, null, null, null);
        _bus?.Dispose();
        _bus = null;
        _support = _catalog.ToModels().Evaluate(Machine);
        _identified = true;
        if (_support.Level == SupportLevel.ReadOnly && IdentifyModes(now)) return;
        if (_support is not { Reason: SupportReason.ExactProfile, Profile: { } entry }) return;

        SupportReport ReadOnly(SupportReason reason) => _support with { Level = SupportLevel.ReadOnly, Reason = reason };
        if (_driver is null)
        {
            _support = ReadOnly(SupportReason.DriverMissing);
            return;
        }

        try
        {
            var profile = _catalog.Find(entry)!;
            if (profile.Firmware is { } expected && _firmware is not null && !Agrees(expected, _firmware.Registers([.. expected.Keys])))
            {
                _support = ReadOnly(SupportReason.ProfileNotConfirmed);
                return;
            }

            _bus = new EcBus();
            var fans = new EcFans(profile, _bus);
            // Tras un cierre inesperado el chip sigue en manual: primero hay que soltarlo, no dudar del perfil.
            var left = new OwnershipLog().Read().Any(fans.Has);
            if (left || fans.LooksRight()) _laptop = fans;
        }
        catch (IOException e)
        {
            // Otro programa puede tenerlo ocupado, sobre todo al encender: se intenta de nuevo.
            _errors["chip de la laptop"] = e.Message;
            (_identified, _nextTry) = (false, now + IdentifyAgain);
        }

        if (_laptop is null) _support = ReadOnly(SupportReason.ProfileNotConfirmed);
    }

    /// <summary>Pregunta a la laptop, sin cambiar nada, si tiene los modos de Lenovo.</summary>
    private bool IdentifyModes(DateTimeOffset now)
    {
        if (!LenovoModes.MayHave(Machine, _firmware)) return false;
        var modes = new LenovoModes(new LenovoPower(), LenovoModes.IsTestedModel(Machine));
        try
        {
            var fits = modes.LooksRight();
            _modesNote = modes.Facts;
            if (!fits) return false;
        }
        catch (IOException e)
        {
            _modesNote = e.Message;
            // Al encender, el controlador de Lenovo puede tardar en estar listo.
            if (++_modesTries < MostModesTries) (_identified, _nextTry) = (false, now + IdentifyAgain);
            return false;
        }

        _modes = modes;
        _support = _support with { Level = SupportLevel.ControlAvailable, Reason = modes.IsTested ? SupportReason.VendorMethod : SupportReason.VendorMethodUntested };
        if (modes.IsTested) FindSpeed();
        return true;
    }

    /// <summary>Las RPM son un extra: si no se pueden leer, los modos funcionan igual.</summary>
    private void FindSpeed()
    {
        if (_driver is null)
        {
            _speedNote = "hace falta PawnIO";
            return;
        }

        try
        {
            var bus = _bus = new EcBus();
            _speed = LenovoFanSpeed.Find(_firmware, bus.Read);
            _speedNote = _speed?.Facts ?? "el firmware no dice dónde están";
        }
        catch (IOException e)
        {
            _speedNote = e.Message;
        }
    }

    private void PollSpeed(DateTimeOffset now)
    {
        if (_speed is null) return;
        // Aparte, porque Windows puede tardar segundos en contestar.
        if (_battery is null && _speed.WantsBattery(now)) _battery = Task.Run(Battery.Read);
        if (_battery is { IsCompleted: true } done)
        {
            _speed.Confirm(done.IsCompletedSuccessfully ? done.Result : null);
            (_battery, _speedNote) = (null, _speed.Facts);
            if (_speed.IsRejected)
            {
                _speed = null;
                return;
            }
        }

        try
        {
            _speed.Poll(now);
        }
        catch (IOException e)
        {
            // Otro programa puede tener el chip ocupado: esa vez no se muestra nada.
            _errors["RPM"] = e.Message;
        }
    }

    private static bool Agrees(IReadOnlyDictionary<string, byte> expected, IReadOnlyDictionary<string, byte>? found) =>
        found is not null && expected.All(e => found[e.Key] == e.Value);

    private void PollLaptop(DateTimeOffset now)
    {
        try
        {
            _laptop?.Poll(now);
            _modes?.Poll(now);
        }
        catch (IOException e)
        {
            // El chip puede estar ocupado un momento. Si la orden falla de verdad, el motor lo verá al escribir.
            _errors[_modes is null ? "chip de la laptop" : "modos de Lenovo"] = e.Message;
        }
    }

    private void AddLaptopFans(List<FanDescriptor> fans, Dictionary<string, FanReading> speeds, DateTimeOffset now)
    {
        if (_laptop is null) return;
        var rpm = _hpRows is { } rows && HpSensors.Fans(rows) is var reported && reported.Count == _laptop.Profile.Fans.Count ? reported : null;
        for (var i = 0; i < _laptop.Profile.Fans.Count; i++)
        {
            var id = EcFans.IdOf(i);
            fans.Add(new FanDescriptor(id, _laptop.Profile.Fans.Count == 1 ? "Ventilador" : $"Ventilador {i + 1}", FanKind.Fan,
                IsControllable: true, CanRestore: true, ReportsRpm: rpm is not null || _laptop.Profile.Fans[i].RpmDividend is not null, MinimumSafePercent: LaptopFloor, NeedsTest: true));
            speeds[id] = new FanReading(_laptop.RpmOf(i) ?? (rpm is not null && now - _hpReceived < 4 * VendorEvery ? rpm[i].Rpm : null), _laptop.PercentOf(i));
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
        ReleaseOwned();
        (_identified, _nextTry) = (false, default);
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

    /// <summary>
    /// Una sola vez, y solo si falta algo por saber. Aparte, porque Windows puede tardar segundos en contestar.
    /// </summary>
    private void StartSurvey(IHardware[] hardware)
    {
        // Mientras el chip esté ocupado no se sabe si hay perfil.
        if (_survey is not null || !_identified) return;
        var laptop = Machine.FormFactor == FormFactor.Laptop && _laptop is null;
        var disks = hardware.All(h => h.HardwareType != HardwareType.Storage);
        var vendor = laptop ? Vendors.Normalize(Machine.Manufacturer) : null;
        _survey = laptop || disks ? Task.Run(() => Survey.Run(laptop ? _firmware : null, vendor, disks)) : Task.FromResult<IReadOnlyList<string>>([]);
    }

    private IReadOnlyList<string> SurveyNotes() => _survey switch
    {
        { IsCompletedSuccessfully: true } done => done.Result,
        { IsFaulted: true } failed => [$"Error al revisar el equipo: {failed.Exception!.InnerException?.GetType().Name}"],
        _ => ["Todavía se está revisando el equipo. Guarda el informe otra vez en un minuto."],
    };

    private IReadOnlyList<string> Notes(IHardware[] hardware, IEnumerable<RawSensor> raw, List<SensorDescriptor> used)
    {
        var shown = used.Select(s => s.Id).ToHashSet();
        return
        [
            $"PawnIO: {_driver ?? "no instalado"}",
            $"Catálogo de laptops: {_catalog.Version}, {_catalog.Source}",
            .. Machine.FormFactor == FormFactor.Laptop ? [FirmwareNote()] : Array.Empty<string>(),
            .. _modesNote is null ? [] : new[] { $"Modos de Lenovo: {_modesNote}" },
            .. _speedNote is null ? [] : new[] { $"RPM de Lenovo: {_speedNote}" },
            .. hardware.Select(h => $"Componente: {h.HardwareType}, {h.Name}"),
            .. _errors.Select(e => $"Error al leer {e.Key}: {e.Value}"),
            .. raw.Where(r => r.Kind == ReadingKind.Control).Select(r => $"Control: {r.Device}, {r.Index}, {r.Name}"),
            .. raw.Where(r => r.Kind is ReadingKind.Temperature or ReadingKind.Fan && !shown.Contains(r.Id))
                .Select(r => $"No mostrado: {r.Device}, {r.Kind}, {r.Name}"),
            .. _isHp ? _hpRows is null ? ["HP WMI: sin datos"] : _hpRows.Select(r =>
                $"HP WMI: {r.Name}, tipo {r.SensorType}, estado {r.Status}, unidad {r.Units}, factor {r.Modifier}, valor {r.Reading}") : [],
            .. SurveyNotes(),
        ];
    }

    /// <summary>Con esto se puede confirmar si otra laptop usa los mismos registros que una conocida.</summary>
    private string FirmwareNote() => _firmware is null ? "Firmware: Windows no entregó la tabla DSDT"
        : $"Firmware: DSDT {_firmware.Id}" + (_firmware.Registers(FanFields) is { } found
            ? ", " + string.Join(", ", found.Select(f => $"{f.Key} {f.Value}")) : "");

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
