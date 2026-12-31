using System.Text.Json.Serialization;
using VentilOS.Core.Hardware;
using VentilOS.Core.Safety;

namespace VentilOS.Core.Control;

/// <summary>Lo que se sabe de un ventilador concreto de este equipo.</summary>
/// <param name="IsPump">El usuario lo marcó como bomba: nunca se detiene.</param>
/// <param name="IsTested">El usuario confirmó que respondió al subirlo.</param>
public sealed record FanSetup(bool IsPump = false, bool IsTested = false, FanMeasurement? Measurement = null);

/// <summary>Todo lo que el servicio necesita para controlar, aunque no haya ninguna aplicación abierta.</summary>
public sealed record ControlPlan
{
    public string? MachineFingerprint { get; init; }
    public IReadOnlyList<string> ControlledFans { get; init; } = [];
    public FanProfile Profile { get; init; } = BuiltInProfiles.Automatic;
    public double CriticalTemperature { get; init; } = 90;
    public IReadOnlyDictionary<string, FanSetup> Setups { get; init; } = new Dictionary<string, FanSetup>();

    /// <summary>En otro equipo no vale ningún permiso anterior.</summary>
    public ControlPlan ForMachine(string fingerprint) => MachineFingerprint == fingerprint
        ? this
        : new ControlPlan { MachineFingerprint = fingerprint, CriticalTemperature = CriticalTemperature };

    /// <exception cref="InvalidDataException">Contiene datos vacíos o desmedidos.</exception>
    public void Check()
    {
        const int most = 128;
        if (ControlledFans.Count > most || Profile.Fans.Count > most || Setups.Count > most
            || ControlledFans.Any(string.IsNullOrWhiteSpace) || Profile.Fans.Values.Any(f => f is null)
            || Setups.Values.Any(s => s is null) || string.IsNullOrWhiteSpace(Profile.Id) || Profile.Name is null
            || Profile.Id.Length > 200 || Profile.Name.Length > 200 || !double.IsFinite(CriticalTemperature))
            throw new InvalidDataException("El plan de control no es válido.");
    }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SetPlan), "plan")]
[JsonDerivedType(typeof(TrySetting), "try")]
[JsonDerivedType(typeof(KeepSetting), "keep")]
[JsonDerivedType(typeof(UndoSetting), "undo")]
[JsonDerivedType(typeof(StartRun), "run")]
[JsonDerivedType(typeof(StopRun), "stop")]
[JsonDerivedType(typeof(UseCatalog), "catalog")]
public abstract record ControlCommand;

/// <summary>Sustituye permisos, perfil activo, datos de ventiladores y límite de temperatura.</summary>
public sealed record SetPlan(ControlPlan Plan) : ControlCommand;

/// <summary>Prueba un ajuste. Se revierte solo si no llega la confirmación.</summary>
public sealed record TrySetting(string FanId, FanSetting Setting) : ControlCommand;

public sealed record KeepSetting(string FanId) : ControlCommand;

public sealed record UndoSetting(string FanId) : ControlCommand;

public sealed record StartRun(string FanId, FanRunKind Kind) : ControlCommand;

public sealed record StopRun(string FanId) : ControlCommand;

/// <summary>Catálogo de laptops nuevo. Solo se acepta con una firma válida.</summary>
public sealed record UseCatalog(string Catalog, string Signature) : ControlCommand;

/// <summary>Lo que ve la aplicación en cada ciclo.</summary>
/// <param name="Settings">Último ajuste confirmado de cada ventilador.</param>
public sealed record ControlState(
    EngineState Engine, ControlPlan Plan, IReadOnlyDictionary<string, FanSetting> Settings,
    IReadOnlyList<EngineEvent> Events);

/// <summary>
/// Une el hardware, el motor y el plan guardado. En Windows vive en el servicio; en desarrollo,
/// dentro de la aplicación con el simulador. Así los dos se comportan igual.
/// </summary>
public sealed class ControlSession : IDisposable
{
    private const int KeptEvents = 50;
    private static readonly TimeSpan LongGap = TimeSpan.FromSeconds(20);

    private readonly Lock _gate = new();
    private readonly IHardwareProvider _hardware;
    private readonly TimeProvider _clock;
    private readonly Action<ControlPlan>? _save;
    private readonly List<EngineEvent> _events = [];
    private SetupHardware _view;
    private FanEngine _engine;
    private EngineState _state;
    private DateTimeOffset _lastTick;

    public ControlSession(IHardwareProvider hardware, TimeProvider clock, bool canControl, ControlPlan plan, Action<ControlPlan>? save = null)
    {
        (_hardware, _clock, _save, CanControl, Plan) = (hardware, clock, save, canControl, plan);
        (_view, _engine, _state) = Start();
    }

    /// <summary>El equipo admite control. Si es falso, no se habilita ningún ventilador.</summary>
    public bool CanControl { get; }
    public ControlPlan Plan { get; private set; }
    public bool IsControlling => CanControl && Plan.ControlledFans.Count > 0;

    /// <summary>Ventiladores con los datos del usuario aplicados: bombas y mínimos medidos.</summary>
    public IReadOnlyList<FanDescriptor> Fans => _view.Fans;

    public ControlState State()
    {
        lock (_gate)
            return new(_state, Plan, _engine.ConfirmedSettings(), [.. _events]);
    }

    public void Tick()
    {
        lock (_gate)
        {
            // Algunas laptops se duermen sin avisar: un salto en el reloj cuenta como reanudación.
            var now = _clock.GetUtcNow();
            if (now - _lastTick > LongGap && _state is { IsSuspended: false })
            {
                _engine.Suspend();
                _engine.Resume();
            }

            _lastTick = now;
            _state = _engine.Tick();
            FollowModes();
            Collect();
        }
    }

    public void Suspend()
    {
        lock (_gate)
        {
            _engine.Suspend();
            _state = _engine.Tick();
        }
    }

    public void Resume()
    {
        lock (_gate)
        {
            _engine.Resume();
            _lastTick = _clock.GetUtcNow();
        }
    }

    public CommandResult Execute(ControlCommand command)
    {
        lock (_gate)
        {
            var result = command switch
            {
                SetPlan c => Use(c.Plan),
                TrySetting c => NeedsTest(c.FanId) && c.Setting is not (AutomaticSetting or ModeSetting) ? CommandResult.TestRequired : _engine.Propose(c.FanId, c.Setting),
                KeepSetting c => Keep(c.FanId),
                UndoSetting c => _engine.Discard(c.FanId),
                StartRun c => _engine.StartRun(c.FanId, c.Kind),
                StopRun c => _engine.StopRun(c.FanId),
                _ => CommandResult.NotSupported,
            };
            _state = _engine.Tick();
            Collect();
            return result;
        }
    }

    public void Dispose()
    {
        lock (_gate) _engine.Dispose();
    }

    private (SetupHardware, FanEngine, EngineState) Start()
    {
        var view = new SetupHardware(_hardware, Plan.Setups);
        var engine = new FanEngine(view, _clock, new SafetyOptions { CriticalTemperature = Plan.CriticalTemperature });
        engine.EventRaised += e =>
        {
            _events.Add(e);
            if (_events.Count > KeptEvents) _events.RemoveAt(0);
        };
        (_view, _engine, _lastTick) = (view, engine, _clock.GetUtcNow());
        engine.Tick();
        ApplyPlan();
        return (view, engine, engine.Tick());
    }

    private CommandResult Use(ControlPlan plan)
    {
        plan = plan with { MachineFingerprint = Plan.MachineFingerprint };
        var setupsChanged = !Same(plan.Setups, Plan.Setups);
        var previous = Plan;
        Plan = plan;
        if (setupsChanged)
        {
            // Los mínimos de cada ventilador forman parte del motor.
            _engine.Dispose();
            (_view, _engine, _state) = Start();
        }

        _engine.SetCriticalTemperature(plan.CriticalTemperature);
        var result = ApplyPlan();
        if (result == CommandResult.Accepted)
        {
            _save?.Invoke(Plan);
            return result;
        }

        // El perfil no encaja con este equipo: se conserva el anterior, pero sí los permisos retirados.
        Plan = plan with { Profile = previous.Profile };
        ApplyPlan();
        _save?.Invoke(Plan);
        return result;
    }

    private CommandResult ApplyPlan()
    {
        foreach (var fan in _view.Fans)
        {
            if (CanControl && Plan.ControlledFans.Contains(fan.Id)) _engine.EnableControl(fan.Id);
            else _engine.DisableControl(fan.Id);
        }

        var tested = Plan.Profile.Fans.Where(f => _view.Fans.Any(v => v.Id == f.Key) && !NeedsTest(f.Key)).ToDictionary();
        return _engine.ApplyProfile(Plan.Profile with { Fans = tested });
    }

    private CommandResult Keep(string fanId)
    {
        var result = _engine.Confirm(fanId);
        if (result != CommandResult.Accepted) return result;
        var settings = _engine.ConfirmedSettings();
        if (settings.GetValueOrDefault(fanId) is ModeSetting)
        {
            // Conservarlo es la forma de comprobar los modos en un modelo que nadie había probado.
            var setups = Plan.Setups.ToDictionary();
            setups[fanId] = (setups.GetValueOrDefault(fanId) ?? new FanSetup()) with { IsTested = true };
            Plan = Plan with { Setups = setups };
        }

        if (FollowModes(always: true)) return result;
        Plan = Plan with
        {
            Profile = new FanProfile(BuiltInProfiles.CustomId, BuiltInProfiles.CustomId,
                Plan.ControlledFans.Where(settings.ContainsKey).ToDictionary(id => id, id => settings[id])),
        };
        _save?.Invoke(Plan);
        return result;
    }

    /// <summary>Con modos del fabricante, el perfil es el modo que está puesto, aunque se cambie con el teclado.</summary>
    /// <returns>Falso si este equipo no se controla por modos.</returns>
    private bool FollowModes(bool always = false)
    {
        if (!CanControl || _view.Fans.FirstOrDefault(f => f.HasModes && Plan.ControlledFans.Contains(f.Id)) is not { } fan) return false;
        var setting = _engine.ConfirmedSettings()[fan.Id];
        if (!always && (NeedsTest(fan.Id) || setting == (Plan.Profile.Fans.GetValueOrDefault(fan.Id) ?? AutomaticSetting.Instance))) return true;
        Plan = Plan with
        {
            Profile = BuiltInProfiles.Create(_view.Sensors, _view.Fans).FirstOrDefault(p => p.Fans.GetValueOrDefault(fan.Id) == setting) ?? BuiltInProfiles.Automatic,
        };
        _save?.Invoke(Plan);
        return true;
    }

    private bool NeedsTest(string fanId) =>
        _view.Fans.FirstOrDefault(f => f.Id == fanId) is { NeedsTest: true } && Plan.Setups.GetValueOrDefault(fanId) is not { IsTested: true };

    private void Collect()
    {
        var measured = _engine.TakeMeasurements();
        if (measured.Count == 0) return;
        var setups = Plan.Setups.ToDictionary();
        foreach (var (id, result) in measured) setups[id] = (setups.GetValueOrDefault(id) ?? new FanSetup()) with { Measurement = result };
        Plan = Plan with { Setups = setups };
        _save?.Invoke(Plan);
        _engine.Dispose();
        (_view, _engine, _state) = Start();
    }

    private static bool Same(IReadOnlyDictionary<string, FanSetup> a, IReadOnlyDictionary<string, FanSetup> b) =>
        a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var y) && x.Value == y);

    /// <summary>El mismo hardware, con lo que el usuario dijo o midió de cada ventilador.</summary>
    private sealed class SetupHardware(IHardwareProvider inner, IReadOnlyDictionary<string, FanSetup> setups) : IHardwareProvider
    {
        // Margen sobre el arranque medido: el polvo y el desgaste lo suben con el tiempo.
        private const double Margin = 5;
        private const double LowestFloor = 10;

        public string Name => inner.Name;
        public IReadOnlyList<SensorDescriptor> Sensors => inner.Sensors;
        public IReadOnlyList<FanDescriptor> Fans { get; } = [.. inner.Fans.Select(f => setups.GetValueOrDefault(f.Id) is not { } setup ? f : f with
        {
            Kind = setup.IsPump ? FanKind.Pump : f.Kind,
            MinimumSafePercent = setup.Measurement is { } m ? Math.Clamp(m.StartPercent + Margin, LowestFloor, 100) : f.MinimumSafePercent,
        })];

        public HardwareSnapshot Read() => inner.Read();
        public void SetFanPercent(string fanId, double percent) => inner.SetFanPercent(fanId, percent);
        public void SetFanMode(string fanId, FanMode mode) => inner.SetFanMode(fanId, mode);
        public void RestoreAutomatic(string fanId) => inner.RestoreAutomatic(fanId);
    }
}
