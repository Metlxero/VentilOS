using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;
using VentilOS.Simulator;

namespace VentilOS.App.Services;

/// <summary>
/// Punto único por el que la interfaz consulta y cambia los ventiladores. En Windows habla con el
/// servicio, que es quien controla. En desarrollo usa la misma lógica dentro del proceso, con el simulador.
/// </summary>
public sealed class ControlService : IDisposable
{
    public const string AutomaticId = BuiltInProfiles.AutomaticId;
    public const string CustomId = BuiltInProfiles.CustomId;

    private static readonly MachineIdentity NoMachine = new("", "", "", "", FormFactor.Unknown);
    private static readonly ControlState Nothing = new(new EngineState(DateTimeOffset.MinValue, [], [], false, false),
        new ControlPlan(), new Dictionary<string, FanSetting>(), []);

    private readonly ConfigStore _store;
    private readonly FeedClient? _feed;
    private readonly SimulatedClock _clock = new();
    private ControlSession? _session;
    private ControlState _control = Nothing;
    private IReadOnlyList<FanProfile> _builtIn = [];
    private long? _waitingFor;
    private ControlPlan? _sentPlan;

    public ControlService(string configPath, SimulatedMachine? machine = null)
    {
        _store = new ConfigStore(configPath);
        (Config, LoadOutcome) = _store.Load();
        Scenario = machine ?? SimulatedMachine.Desktop;
        StartSimulation(Scenario);
    }

    /// <summary>Usa el equipo real a través del servicio.</summary>
    public ControlService(string configPath, FeedClient feed, IWindowsSetup? setup = null)
    {
        _store = new ConfigStore(configPath);
        (Config, LoadOutcome) = _store.Load();
        (_feed, Setup, Link) = (feed, setup, FeedStatus.Connecting);
        Support = new SupportReport(NoMachine, SupportLevel.ReadOnly, SupportReason.ModelUnknown, null, []);
    }

    public AppConfig Config { get; private set; }
    public ConfigLoadOutcome LoadOutcome { get; }
    public bool SaveFailed { get; private set; }
    public IWindowsSetup? Setup { get; }

    /// <summary>Solo existen con el simulador.</summary>
    public SimulatedMachine? Scenario { get; private set; }
    public SimulatedHardware? Simulation { get; private set; }

    /// <summary>Estado de la conexión con el servicio. Con el simulador siempre está conectado.</summary>
    public FeedStatus Link { get; private set; } = FeedStatus.Connected;
    public HardwareReport? Report { get; private set; }
    public MachineIdentity Machine => Report?.Machine ?? NoMachine;
    public SupportReport Support { get; private set; } = null!;
    public ControlMethod? Method => Report?.Method;
    public bool NeedsDriver => Report is { DriverInstalled: false };

    public EngineState State => _control.Engine;
    /// <summary>El plan recién enviado, hasta que el servicio responde. Después, el que cumple el servicio.</summary>
    public ControlPlan Plan => _sentPlan ?? _control.Plan;
    public IReadOnlyList<EngineEvent> Events => _control.Events;
    public IReadOnlyList<SensorDescriptor> Sensors { get; private set; } = [];
    public IReadOnlyList<FanDescriptor> Fans { get; private set; } = [];

    public IReadOnlyList<FanProfile> CustomProfiles => [.. Config.CustomProfiles.Where(p => p.Id != CustomId)];
    public IReadOnlyList<FanDescriptor> ControllableFans => [.. Fans.Where(f => f is { IsControllable: true, CanRestore: true })];
    public bool CanControl => Support.Level == SupportLevel.ControlAvailable && ControllableFans.Count > 0;
    public bool HasPermission => Config.ControlledFans.Count > 0;

    /// <summary>Primer ventilador con permiso que aún no se comprobó que responde.</summary>
    public FanDescriptor? UntestedFan => Fans.FirstOrDefault(f =>
        Config.ControlledFans.Contains(f.Id) && !f.HasModes && NeedsTest(f.Id));

    /// <summary>Laptop que solo cambia entre los modos del fabricante.</summary>
    public bool UsesModes => ControllableFans is { Count: > 0 } fans && fans.All(f => f.HasModes);

    /// <summary>Nadie ha conservado todavía un modo en este modelo: cada cambio se prueba y se deshace solo.</summary>
    public bool MustTryModes => UsesModes && NeedsTest(ControllableFans[0].Id);

    /// <summary>Velocidades listas que admite este equipo, de la más tranquila a la más fuerte.</summary>
    public IReadOnlyList<string> SpeedIds => [AutomaticId, .. _builtIn.Select(p => p.Id)];

    public bool NeedsTest(string fanId) =>
        Fans.Any(f => f.Id == fanId && f.NeedsTest) && Plan.Setups.GetValueOrDefault(fanId) is not { IsTested: true };

    /// <summary>Hay algún ventilador que ya obedece las teclas de velocidad.</summary>
    public bool HasReadyFan => Config.ControlledFans.Any(id => Fans.Any(f => f.Id == id && (f.HasModes || !NeedsTest(id))));

    public event Action? Updated;

    /// <summary>Cambió algo que obliga a rehacer las pantallas: el equipo, los perfiles o los permisos.</summary>
    public event Action? Restructured;

    /// <summary>El equipo rechazó una orden.</summary>
    public event Action<CommandResult>? Refused;

    public void Advance(TimeSpan time)
    {
        if (_session is not null)
        {
            _clock.Advance(time);
            _session.Tick();
        }

        Refresh();
    }

    public void SwitchMachine(SimulatedMachine machine)
    {
        _session!.Dispose();
        Scenario = machine;
        StartSimulation(machine);
        Restructured?.Invoke();
    }

    /// <summary>Hay que explicar qué se escribirá antes de aceptar el permiso.</summary>
    public bool IsReviewing { get; private set; }

    /// <summary>El usuario quiere controlar. En una laptop, primero se le muestra cómo se hará.</summary>
    public void AskToControl()
    {
        if (Method is null)
        {
            CompleteSetup(allow: true);
            return;
        }

        IsReviewing = true;
        Restructured?.Invoke();
    }

    public void CancelReview()
    {
        IsReviewing = false;
        Restructured?.Invoke();
    }

    public void CompleteSetup(bool allow)
    {
        IsReviewing = false;
        Save(Config with { SetupCompleted = true });
        if (allow) SendPlan([.. ControllableFans.Select(f => f.Id)], BuiltInProfiles.BalancedId);
        else SendPlan([], AutomaticId);
        Restructured?.Invoke();
    }

    public void Revoke()
    {
        SendPlan([], AutomaticId);
        Restructured?.Invoke();
    }

    public void SetPermission(string fanId, bool allowed)
    {
        if (allowed && Method is not null && !HasPermission)
        {
            AskToControl();
            return;
        }

        SendPlan(allowed
            ? [.. Config.ControlledFans.Append(fanId).Distinct()]
            : [.. Config.ControlledFans.Where(f => f != fanId)], Config.ActiveProfileId);
        Restructured?.Invoke();
    }

    public void Apply(string profileId)
    {
        if (Find(profileId) is not { } profile) return;
        if (MustTryModes && profile.Fans.GetValueOrDefault(ControllableFans[0].Id) is ModeSetting mode) Try(ControllableFans[0].Id, mode);
        else SendPlan(Config.ControlledFans, profileId);
    }

    public void Try(string fanId, FanSetting setting) => Send(new TrySetting(fanId, setting));

    /// <summary>Conserva el cambio en prueba y lo guarda como ajuste propio.</summary>
    public void Keep(string fanId) => Send(new KeepSetting(fanId));

    public void Undo(string fanId) => Send(new UndoSetting(fanId));

    /// <summary>El servicio vuelve a comprobar la firma antes de usarlo.</summary>
    public void UseCatalog(string text, string signature) => _feed?.Send(new UseCatalog(text, signature));

    public void Identify(string fanId) => Send(new StartRun(fanId, FanRunKind.Identify));

    public void Measure(string fanId) => Send(new StartRun(fanId, FanRunKind.Calibrate));

    public void StopRun(string fanId) => Send(new StopRun(fanId));

    /// <summary>En una laptop el chip los mueve juntos: la prueba de uno vale para todos.</summary>
    public void MarkTested(string fanId)
    {
        var setups = Plan.Setups.ToDictionary();
        foreach (var id in Method is null ? [fanId] : Config.ControlledFans)
            setups[id] = (setups.GetValueOrDefault(id) ?? new FanSetup()) with { IsTested = true };
        SendPlan(Config.ControlledFans, Config.ActiveProfileId, setups);
        Restructured?.Invoke();
    }

    public void SetSetup(string fanId, Func<FanSetup, FanSetup> change)
    {
        var setups = Plan.Setups.ToDictionary();
        setups[fanId] = change(setups.GetValueOrDefault(fanId) ?? new FanSetup());
        SendPlan(Config.ControlledFans, Config.ActiveProfileId, setups);
        Restructured?.Invoke();
    }

    public FanSetting SettingOf(string fanId) => _control.Settings.GetValueOrDefault(fanId) ?? AutomaticSetting.Instance;

    public void SaveProfile(string name)
    {
        var profile = new FanProfile($"user-{Guid.NewGuid():N}", name.Trim(), Config.ControlledFans.ToDictionary(id => id, SettingOf));
        Save(Config with { CustomProfiles = [.. Config.CustomProfiles, profile] });
        Apply(profile.Id);
        Restructured?.Invoke();
    }

    public void DeleteProfile(string id)
    {
        if (Config.ActiveProfileId == id) Apply(AutomaticId);
        Save(Config with { CustomProfiles = [.. Config.CustomProfiles.Where(p => p.Id != id)] });
        Restructured?.Invoke();
    }

    public void RenameFan(string fanId, string name)
    {
        var names = Config.FanNames.Where(n => n.Key != fanId).ToDictionary();
        if (!string.IsNullOrWhiteSpace(name)) names[fanId] = name.Trim();
        Save(Config with { FanNames = names });
        Updated?.Invoke();
    }

    public void SetCritical(double temperature)
    {
        Save(Config with { CriticalTemperature = temperature });
        SendPlan(Config.ControlledFans, Config.ActiveProfileId);
    }

    public void Import(string text)
    {
        var config = ConfigStore.Import(text);
        if (Report is not null) config = config.ForMachine(Machine);
        Save(config);
        SendPlan(config.ControlledFans, config.ActiveProfileId);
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

    public string FanName(FanDescriptor fan) => Config.FanNames.GetValueOrDefault(fan.Id) ?? Texts.Name(fan.Name);

    public string SensorName(SensorDescriptor sensor) => Texts.Name(sensor.Name);

    public string ProfileName(string id) => Texts.Has("key." + id) ? Texts.Get("key." + id)
        : CustomProfiles.FirstOrDefault(p => p.Id == id)?.Name ?? Texts.Get("details.custom");

    public void Dispose()
    {
        _session?.Dispose();
        _feed?.Dispose();
    }

    private void StartSimulation(SimulatedMachine scenario)
    {
        Simulation = new SimulatedHardware(scenario, _clock);
        var catalog = new ModelCatalog([
            new CatalogEntry(SimulatedMachine.Laptop.Identity.Model, "Simulador", "Simulador", ProfileTrust.Untested, CanRestore: true),
        ]);
        var modes = scenario.Fans.FirstOrDefault(f => f.HasModes);
        var support = catalog.Evaluate(scenario.Detect(), scenario.Fans.Any(f => f is { IsControllable: true, CanRestore: true }), modes is not null);
        if (modes is { NeedsTest: true }) support = support with { Reason = SupportReason.VendorMethodUntested };
        Report = new HardwareReport("simulador", scenario.Identity, true, support, scenario.Method, scenario.Sensors, scenario.Fans, false, [], []);
        Config = Config.ForMachine(scenario.Identity);
        _session = new ControlSession(Simulation, _clock, support.Level == SupportLevel.ControlAvailable, new ControlPlan
        {
            MachineFingerprint = scenario.Identity.Fingerprint, CriticalTemperature = Config.CriticalTemperature,
        });
        Adopt(FeedStatus.Connected, Report, _session.State());
        if (HasSavedControl()) SendPlan(Config.ControlledFans, Config.ActiveProfileId);
        else SyncConfig();
    }

    private bool HasSavedControl() => CanControl && Config.ControlledFans.Count > 0;

    private void Adopt(FeedStatus link, HardwareReport? report, ControlState control)
    {
        (Link, Report, _control) = (link, report, control);
        if (Method is null) IsReviewing = false;
        Support = report?.Support ?? new SupportReport(NoMachine, SupportLevel.ReadOnly, SupportReason.ModelUnknown, null, []);
        Sensors = [.. control.Engine.Sensors.Select(s => s.Sensor)];
        Fans = [.. control.Engine.Fans.Select(f => f.Fan)];
        _builtIn = BuiltInProfiles.Create(Sensors, Fans);
        // Sin conexión no se sabe qué equipo es: no hay que tomarlo por uno distinto.
        if (report is not null) Config = Config.ForMachine(report.Machine);
    }

    private FanProfile? Find(string id) => id == AutomaticId
        ? BuiltInProfiles.Automatic
        : _builtIn.Concat(Config.CustomProfiles).FirstOrDefault(p => p.Id == id);

    private void SendPlan(IReadOnlyList<string> fans, string profileId, IReadOnlyDictionary<string, FanSetup>? setups = null)
    {
        var profile = Find(profileId) ?? BuiltInProfiles.Automatic;
        // Se muestra al instante. Si el equipo no lo acepta, el estado que devuelve lo corrige.
        Config = Config with { ControlledFans = fans, ActiveProfileId = profile.Id };
        var plan = new ControlPlan
        {
            ControlledFans = fans, Profile = profile, CriticalTemperature = Config.CriticalTemperature, Setups = setups ?? Plan.Setups,
        };
        if (_feed is not null) _sentPlan = plan;
        Send(new SetPlan(plan));
    }

    private void Send(ControlCommand command)
    {
        if (_session is not null)
        {
            var result = _session.Execute(command);
            if (result != CommandResult.Accepted) Refused?.Invoke(result);
        }
        else
        {
            // Sin conexión la orden se pierde a propósito: no debe cumplirse más tarde por sorpresa.
            if (_feed!.Send(command) is { } number) _waitingFor = number;
            else _sentPlan = null;
        }

        Refresh();
    }

    private void Refresh()
    {
        if (_session is not null)
        {
            _control = _session.State();
            if (!_control.Engine.Fans.Select(f => f.Fan).SequenceEqual(Fans))
            {
                Adopt(Link, Report, _control);
                Restructured?.Invoke();
            }
        }
        else if (!Receive()) return;
        if (_waitingFor is null) SyncConfig();
        Updated?.Invoke();
    }

    /// <returns>Falso si las pantallas ya se rehicieron.</returns>
    private bool Receive()
    {
        var state = _feed!.State;
        // Entre un informe nuevo y su primer estado se conserva lo que había.
        if (state is { Status: FeedStatus.Connected, Control: null }) return true;
        if (state.Reply is { } reply && reply.Number >= _waitingFor)
        {
            (_waitingFor, _sentPlan) = (null, null);
            if (reply.Result != CommandResult.Accepted) Refused?.Invoke(reply.Result);
        }

        var control = state.Control ?? Nothing;
        var changed = state.Status != Link || !ReferenceEquals(state.Report, Report)
            || !control.Engine.Fans.Select(f => f.Fan).SequenceEqual(Fans) || !control.Engine.Sensors.Select(s => s.Sensor).SequenceEqual(Sensors);
        if (!changed)
        {
            _control = control;
            return true;
        }

        if (state.Status != FeedStatus.Connected) (_waitingFor, _sentPlan) = (null, null);
        Adopt(state.Status, state.Report, control);
        if (_waitingFor is null) SyncConfig();
        Restructured?.Invoke();
        Updated?.Invoke();
        return false;
    }

    /// <summary>El plan que cumple el equipo manda sobre lo que recordaba la aplicación.</summary>
    private void SyncConfig()
    {
        if (Report is null || Link != FeedStatus.Connected) return;
        var plan = Plan;
        var profiles = Config.CustomProfiles;
        if (plan.Profile.Id != AutomaticId && _builtIn.All(p => p.Id != plan.Profile.Id)
            && !ReferenceEquals(profiles.FirstOrDefault(p => p.Id == plan.Profile.Id), plan.Profile)
            && (plan.Profile.Id == CustomId || profiles.All(p => p.Id != plan.Profile.Id)))
            profiles = [.. profiles.Where(p => p.Id != plan.Profile.Id), plan.Profile];

        if (Config.ControlledFans.SequenceEqual(plan.ControlledFans) && Config.ActiveProfileId == plan.Profile.Id
            && Config.CriticalTemperature == plan.CriticalTemperature && SameProfiles(profiles)) return;
        Save(Config with
        {
            ControlledFans = plan.ControlledFans, ActiveProfileId = plan.Profile.Id, CriticalTemperature = plan.CriticalTemperature, CustomProfiles = profiles,
        });
    }

    // El estado llega cada segundo como un objeto nuevo: se compara el contenido para no escribir el disco sin motivo.
    private bool SameProfiles(IReadOnlyList<FanProfile> profiles) => ReferenceEquals(profiles, Config.CustomProfiles)
        || ConfigStore.Export(Config with { CustomProfiles = profiles }) == ConfigStore.Export(Config);
}
