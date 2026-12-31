using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;
using VentilOS.Core.Safety;
using VentilOS.Simulator;

namespace VentilOS.App.Services;

/// <summary>
/// Punto único por el que la interfaz consulta y cambia los ventiladores. En Windows muestra lo que
/// lee el servicio, sin control todavía. En desarrollo usa el simulador dentro del mismo proceso.
/// </summary>
public sealed class ControlService : IDisposable
{
    public const string AutomaticId = "automatic";
    public const string CustomId = "custom";

    private readonly ConfigStore _store;
    private readonly FeedClient? _feed;
    private TimeProvider _clock = null!;
    private FanEngine _engine = null!;
    private IReadOnlyList<FanProfile> _builtIn = [];

    public ControlService(string configPath, SimulatedMachine? machine = null)
    {
        _store = new ConfigStore(configPath);
        (Config, LoadOutcome) = _store.Load();
        Scenario = machine ?? SimulatedMachine.Desktop;
        Start();
    }

    /// <summary>Usa el equipo real a través del servicio.</summary>
    public ControlService(string configPath, FeedClient feed, IWindowsSetup? setup = null)
    {
        _store = new ConfigStore(configPath);
        (Config, LoadOutcome) = _store.Load();
        (_feed, Setup) = (feed, setup);
        Start();
    }

    public AppConfig Config { get; private set; }
    public ConfigLoadOutcome LoadOutcome { get; }
    public bool SaveFailed { get; private set; }
    public MachineIdentity Machine { get; private set; } = null!;
    public IHardwareProvider Hardware { get; private set; } = null!;
    public IWindowsSetup? Setup { get; }

    /// <summary>Solo existen con el simulador.</summary>
    public SimulatedMachine? Scenario { get; private set; }
    public SimulatedHardware? Simulation { get; private set; }

    /// <summary>Estado de la conexión con el servicio. Con el simulador siempre está conectado.</summary>
    public FeedStatus Link { get; private set; } = FeedStatus.Connected;
    public HardwareReport? Report { get; private set; }
    public bool NeedsDriver => Report is { DriverInstalled: false };
    public SupportReport Support { get; private set; } = null!;
    public EngineState State { get; private set; } = null!;

    public IReadOnlyList<FanProfile> CustomProfiles => [.. Config.CustomProfiles.Where(p => p.Id != CustomId)];
    public IReadOnlyList<FanDescriptor> ControllableFans => [.. Hardware.Fans.Where(f => f is { IsControllable: true, CanRestore: true })];
    public bool CanControl => Support.Level == SupportLevel.ControlAvailable && ControllableFans.Count > 0;
    public bool HasPermission => Config.ControlledFans.Count > 0;

    public event Action? Updated;

    /// <summary>Cambió algo que obliga a rehacer las pantallas: el equipo, los perfiles o los permisos.</summary>
    public event Action? Restructured;

    public void Advance(TimeSpan time)
    {
        if (_clock is SimulatedClock simulated) simulated.Advance(time);
        else if (_feed!.State is var state && (state.Status != Link || !ReferenceEquals(state.Report, Report)))
        {
            // Se conectó, se perdió la conexión o apareció un sensor.
            _engine.Dispose();
            Start();
            Restructured?.Invoke();
        }

        Refresh();
    }

    public void SwitchMachine(SimulatedMachine machine)
    {
        _engine.Dispose();
        Scenario = machine;
        Start();
        Restructured?.Invoke();
    }

    public void CompleteSetup(bool allow)
    {
        Save(Config with
        {
            SetupCompleted = true,
            ActiveProfileId = allow ? BuiltInProfiles.BalancedId : AutomaticId,
        });
        if (allow) Grant();
        else Restructured?.Invoke();
    }

    public void Grant() => SetPermission([.. ControllableFans.Select(f => f.Id)]);

    public void Revoke()
    {
        Save(Config with { ActiveProfileId = AutomaticId });
        SetPermission([]);
    }

    public void SetPermission(string fanId, bool allowed) => SetPermission(allowed
        ? [.. Config.ControlledFans.Append(fanId).Distinct()]
        : [.. Config.ControlledFans.Where(f => f != fanId)]);

    public void Apply(string profileId)
    {
        if (ApplyToEngine(profileId)) Save(Config with { ActiveProfileId = profileId });
        Refresh();
    }

    public CommandResult Try(string fanId, FanSetting setting)
    {
        var result = _engine.Propose(fanId, setting);
        Refresh();
        return result;
    }

    /// <summary>Conserva el cambio en prueba y lo guarda como ajuste propio.</summary>
    public void Keep(string fanId)
    {
        _engine.Confirm(fanId);
        var custom = new FanProfile(CustomId, CustomId, Config.ControlledFans.ToDictionary(id => id, _engine.ConfirmedSetting));
        Save(Config with
        {
            CustomProfiles = [.. Config.CustomProfiles.Where(p => p.Id != CustomId), custom],
            ActiveProfileId = CustomId,
        });
        Refresh();
    }

    public void Undo(string fanId)
    {
        _engine.Discard(fanId);
        Refresh();
    }

    public FanSetting SettingOf(string fanId) => _engine.ConfirmedSetting(fanId);

    public void SaveProfile(string name)
    {
        var profile = new FanProfile($"user-{Guid.NewGuid():N}", name.Trim(),
            Config.ControlledFans.ToDictionary(id => id, _engine.ConfirmedSetting));
        Save(Config with { CustomProfiles = [.. Config.CustomProfiles, profile], ActiveProfileId = profile.Id });
        Restructured?.Invoke();
    }

    public void DeleteProfile(string id)
    {
        Save(Config with { CustomProfiles = [.. Config.CustomProfiles.Where(p => p.Id != id)] });
        if (Config.ActiveProfileId == id) Apply(AutomaticId);
        Restructured?.Invoke();
    }

    public void RenameFan(string fanId, string name)
    {
        var names = Config.FanNames.Where(n => n.Key != fanId).ToDictionary();
        if (!string.IsNullOrWhiteSpace(name)) names[fanId] = name.Trim();
        Save(Config with { FanNames = names });
        Refresh();
    }

    public void SetCritical(double temperature)
    {
        Save(Config with { CriticalTemperature = temperature });
        _engine.Dispose();
        StartEngine();
        Refresh();
    }

    public void Import(string text)
    {
        var config = ConfigStore.Import(text);
        _engine.Dispose();
        Config = config;
        Start();
        Save(Config);
        Restructured?.Invoke();
    }

    public void Save(AppConfig config)
    {
        Config = config;
        try
        {
            _store.Save(config);
            SaveFailed = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // El programa sigue funcionando con los ajustes en memoria y avisa en Ajustes.
            SaveFailed = true;
        }
    }

    public string FanName(FanDescriptor fan) =>
        Config.FanNames.GetValueOrDefault(fan.Id) ?? Texts.Name(fan.Name);

    public string SensorName(SensorDescriptor sensor) => Texts.Name(sensor.Name);

    public void Dispose()
    {
        _engine.Dispose();
        _feed?.Dispose();
    }

    private void Start()
    {
        if (_feed is not null) StartReal(_feed.State);
        else StartSimulation(Scenario!);
        _builtIn = BuiltInProfiles.Create(Hardware);
        StartEngine();
    }

    private void StartReal(FeedState state)
    {
        _clock = TimeProvider.System;
        (Link, Report) = (state.Status, state.Report);
        Hardware = new FeedHardware(_feed!, Report);
        Machine = Report?.Machine ?? new MachineIdentity("", "", "", "", FormFactor.Unknown);
        Support = new SupportReport(Machine, SupportLevel.ReadOnly, SupportReason.ReadOnlyVersion, null, []);
        // Sin conexión no se sabe qué equipo es: no hay que tomarlo por uno distinto.
        if (Report is not null) Config = Config.ForMachine(Machine);
    }

    private void StartSimulation(SimulatedMachine scenario)
    {
        var clock = new SimulatedClock();
        _clock = clock;
        Hardware = Simulation = new SimulatedHardware(scenario, clock);
        Machine = scenario.Identity;
        var catalog = new ModelCatalog([
            new CatalogEntry(SimulatedMachine.Laptop.Identity.Model, "Simulador", "Simulador", ProfileTrust.Untested, CanRestore: true),
        ]);
        Support = catalog.Evaluate(scenario.Detect(), scenario.Fans.Any(f => f is { IsControllable: true, CanRestore: true }));
        Config = Config.ForMachine(Machine);
    }

    private void StartEngine()
    {
        _engine = new FanEngine(Hardware, _clock, new SafetyOptions { CriticalTemperature = Config.CriticalTemperature });
        State = _engine.Tick();
        if (Support.Level == SupportLevel.ControlAvailable)
            foreach (var id in Config.ControlledFans) _engine.EnableControl(id);
        if (!ApplyToEngine(Config.ActiveProfileId)) Config = Config with { ActiveProfileId = AutomaticId };
        State = _engine.Tick();
    }

    private void SetPermission(string[] fans)
    {
        foreach (var fan in Hardware.Fans)
        {
            if (!fans.Contains(fan.Id)) _engine.DisableControl(fan.Id);
            else _engine.EnableControl(fan.Id);
        }

        Save(Config with { ControlledFans = fans });
        ApplyToEngine(Config.ActiveProfileId);
        Refresh();
        Restructured?.Invoke();
    }

    private bool ApplyToEngine(string id)
    {
        var profile = id == AutomaticId
            ? new FanProfile(AutomaticId, AutomaticId, new Dictionary<string, FanSetting>())
            : _builtIn.Concat(Config.CustomProfiles).FirstOrDefault(p => p.Id == id);
        return profile is not null && _engine.ApplyProfile(profile) == CommandResult.Accepted;
    }

    private void Refresh()
    {
        State = _engine.Tick();
        Updated?.Invoke();
    }
}
