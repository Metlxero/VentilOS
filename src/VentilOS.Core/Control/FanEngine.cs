using VentilOS.Core.Hardware;
using VentilOS.Core.Safety;

namespace VentilOS.Core.Control;

/// <summary>
/// Lee los sensores, calcula la velocidad de cada ventilador y aplica las protecciones.
/// Ningún ventilador se toca hasta que el usuario lo habilita.
/// </summary>
public sealed class FanEngine : IDisposable
{
    private sealed class Fan(FanDescriptor descriptor)
    {
        public readonly FanDescriptor Descriptor = descriptor;
        public bool Enabled;
        public FanSetting Setting = AutomaticSetting.Instance;
        public FanSetting? Confirmed;
        public DateTimeOffset? ConfirmBy;
        public HysteresisFilter? Hysteresis;

        /// <summary>Verdadero desde la primera escritura hasta que el firmware recupera el control.</summary>
        public bool Owned;
        public double? Commanded;
        /// <summary>Último modo pedido y cumplido. Null si toca volver a pedirlo.</summary>
        public FanMode? CommandedMode;
        public DateTimeOffset LastWrite;
        public int WriteFailures;
        public bool Faulted;
        public bool RestoreFailureReported;

        public bool SafeMode;
        public DateTimeOffset? HealthySince;

        public DateTimeOffset? ZeroRpmSince;
        public bool Stalled;
        public bool RpmUnknown;

        public FanRun? Run;

        public double Floor => Descriptor.Kind == FanKind.Pump
            ? Math.Max(Descriptor.MinimumSafePercent, SafetyOptions.MinimumPumpPercent)
            : Descriptor.MinimumSafePercent;

        public void ClearPending() => (Confirmed, ConfirmBy) = (null, null);

        public void ClearStall() => (ZeroRpmSince, Stalled, RpmUnknown) = (null, false, false);
    }

    private readonly Lock _gate = new();
    private readonly IHardwareProvider _hardware;
    private readonly TimeProvider _clock;
    private SafetyOptions _options;
    private readonly SensorHealthMonitor _health;
    private readonly SensorHistory _history = new();
    private readonly Dictionary<string, Fan> _fans;
    private readonly Dictionary<string, SensorHealth> _sensorHealth = [];
    private readonly Dictionary<string, double> _validTemperatures = [];

    private readonly Dictionary<string, FanMeasurement> _measurements = [];
    private HardwareSnapshot? _snapshot;
    private DateTimeOffset? _lastTick;
    private bool _readFailed;
    private bool _critical;
    private bool _suspended;
    private bool _disposed;

    public FanEngine(IHardwareProvider hardware, TimeProvider clock, SafetyOptions? options = null)
    {
        _hardware = hardware;
        _clock = clock;
        _options = options ?? new SafetyOptions();
        _health = new SensorHealthMonitor(_options);
        _fans = hardware.Fans.ToDictionary(f => f.Id, f => new Fan(f));
    }

    /// <summary>Se invoca dentro del ciclo de control: el receptor debe volver rápido.</summary>
    public event Action<EngineEvent>? EventRaised;

    /// <summary>Registra el consentimiento del usuario para controlar un ventilador.</summary>
    public CommandResult EnableControl(string fanId)
    {
        lock (_gate)
        {
            if (!_fans.TryGetValue(fanId, out var fan)) return CommandResult.UnknownFan;
            if (!fan.Descriptor.IsControllable) return CommandResult.ReadOnlyFan;
            if (!fan.Descriptor.CanRestore) return CommandResult.NoSafeRestore;
            fan.Enabled = true;
            return CommandResult.Accepted;
        }
    }

    public CommandResult DisableControl(string fanId)
    {
        lock (_gate)
        {
            if (!_fans.TryGetValue(fanId, out var fan)) return CommandResult.UnknownFan;
            fan.Run = null;
            Restore(fan);
            Assign(fan, AutomaticSetting.Instance);
            fan.ClearPending();
            fan.Enabled = false;
            return CommandResult.Accepted;
        }
    }

    /// <summary>Aplica un ajuste nuevo que se revierte solo si no se confirma a tiempo.</summary>
    public CommandResult Propose(string fanId, FanSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        lock (_gate)
        {
            if (_suspended) return CommandResult.Suspended;
            var check = Validate(fanId, setting);
            if (check != CommandResult.Accepted) return check;

            var fan = _fans[fanId];
            // Si ya había un cambio sin confirmar, se conserva el último ajuste confirmado.
            fan.Confirmed ??= fan.Setting;
            fan.ConfirmBy = _clock.GetUtcNow() + _options.ConfirmationTimeout;
            Assign(fan, setting);
            return CommandResult.Accepted;
        }
    }

    public CommandResult Confirm(string fanId)
    {
        lock (_gate)
        {
            if (!_fans.TryGetValue(fanId, out var fan)) return CommandResult.UnknownFan;
            // Una confirmación que llega tarde no revive un cambio vencido.
            if (fan.ConfirmBy is { } limit && _clock.GetUtcNow() < limit) fan.ClearPending();
            return CommandResult.Accepted;
        }
    }

    /// <summary>Deshace ahora un cambio sin confirmar, sin esperar a que venza.</summary>
    public CommandResult Discard(string fanId)
    {
        lock (_gate)
        {
            if (!_fans.TryGetValue(fanId, out var fan)) return CommandResult.UnknownFan;
            RevertPending(fan);
            return CommandResult.Accepted;
        }
    }

    /// <summary>Último ajuste confirmado. Un cambio en prueba no cuenta.</summary>
    public FanSetting ConfirmedSetting(string fanId)
    {
        lock (_gate)
        {
            var fan = _fans[fanId];
            return fan.Confirmed ?? fan.Setting;
        }
    }

    /// <summary>Aplica un perfil ya guardado a los ventiladores habilitados. Es todo o nada.</summary>
    public CommandResult ApplyProfile(FanProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        lock (_gate)
        {
            foreach (var (fanId, setting) in profile.Fans)
            {
                var check = Validate(fanId, setting);
                if (check is not (CommandResult.Accepted or CommandResult.ConsentRequired)) return check;
            }

            foreach (var fan in _fans.Values.Where(f => f.Enabled))
            {
                fan.ClearPending();
                Assign(fan, profile.Fans.GetValueOrDefault(fan.Descriptor.Id, AutomaticSetting.Instance));
            }

            return CommandResult.Accepted;
        }
    }

    public IReadOnlyDictionary<string, FanSetting> ConfirmedSettings()
    {
        lock (_gate) return _fans.ToDictionary(f => f.Key, f => f.Value.Confirmed ?? f.Value.Setting);
    }

    public void SetCriticalTemperature(double temperature)
    {
        lock (_gate) _options = _options with { CriticalTemperature = temperature };
    }

    /// <summary>Empieza una prueba. Se interrumpe sola si el equipo se calienta o falta un sensor.</summary>
    public CommandResult StartRun(string fanId, FanRunKind kind)
    {
        lock (_gate)
        {
            if (_suspended) return CommandResult.Suspended;
            var check = Validate(fanId, AutomaticSetting.Instance);
            if (check != CommandResult.Accepted) return check;
            var fan = _fans[fanId];
            if (fan.Descriptor.HasModes) return CommandResult.NotSupported;
            // Medir obliga a detener el ventilador, y una bomba no se detiene nunca.
            if (kind == FanRunKind.Calibrate && (fan.Descriptor.Kind == FanKind.Pump || !fan.Descriptor.ReportsRpm)) return CommandResult.NotSupported;
            if (_fans.Values.Any(f => f.Run is not null)) return CommandResult.NotSupported;
            if (!IsCoolEnoughToTest()) return CommandResult.TooHot;
            RevertPending(fan);
            fan.Run = new FanRun(kind);
            Raise(EngineEventCode.RunStarted, fanId);
            return CommandResult.Accepted;
        }
    }

    public CommandResult StopRun(string fanId)
    {
        lock (_gate)
        {
            if (!_fans.TryGetValue(fanId, out var fan)) return CommandResult.UnknownFan;
            if (fan.Run is not null) Abort(fan);
            return CommandResult.Accepted;
        }
    }

    /// <summary>Entrega las mediciones terminadas, una sola vez.</summary>
    public IReadOnlyDictionary<string, FanMeasurement> TakeMeasurements()
    {
        lock (_gate)
        {
            var taken = new Dictionary<string, FanMeasurement>(_measurements);
            _measurements.Clear();
            return taken;
        }
    }

    /// <summary>Ejecuta un ciclo completo. El servicio lo llama una vez por segundo.</summary>
    public EngineState Tick()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var now = _clock.GetUtcNow();
            var elapsed = _lastTick is { } last ? now - last : TimeSpan.Zero;
            _lastTick = now;
            if (_suspended) return BuildState(now);

            ReadHardware(now);
            UpdateCritical(now);
            foreach (var fan in _fans.Values.Where(f => f.Enabled))
            {
                RevertIfExpired(fan, now);
                if (fan.Descriptor.HasModes)
                {
                    FollowKeyboard(fan);
                    DriveMode(fan, now);
                    continue;
                }

                Drive(fan, now, elapsed);
                CheckRotation(fan, now);
            }

            return BuildState(now);
        }
    }

    /// <summary>Devuelve todos los ventiladores al firmware antes de suspender el equipo.</summary>
    public void Suspend()
    {
        lock (_gate)
        {
            if (_suspended) return;
            _suspended = true;
            foreach (var fan in _fans.Values)
            {
                fan.Run = null;
                RevertPending(fan);
                Restore(fan);
            }

            Raise(EngineEventCode.Suspended);
        }
    }

    /// <summary>Tras reanudar, el control vuelve solo cuando los sensores llevan un tiempo sanos.</summary>
    public void Resume()
    {
        lock (_gate)
        {
            if (!_suspended) return;
            _suspended = false;
            _critical = false;
            _lastTick = null;
            _health.Reset();
            foreach (var fan in _fans.Values.Where(f => f is { Enabled: true, Descriptor.HasModes: false })) (fan.SafeMode, fan.HealthySince) = (true, null);
            Raise(EngineEventCode.Resumed);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var fan in _fans.Values) Restore(fan);
        }
    }

    private CommandResult Validate(string fanId, FanSetting setting)
    {
        if (!_fans.TryGetValue(fanId, out var fan)) return CommandResult.UnknownFan;
        if (!fan.Descriptor.IsControllable) return CommandResult.ReadOnlyFan;
        if (setting is not AutomaticSetting && setting is ModeSetting != fan.Descriptor.HasModes) return CommandResult.NotSupported;
        if (setting switch { CurveSetting c => c.Source, QuietSetting q => q.Source, _ => null } is { } source && source.Inputs.Any(i =>
                !_hardware.Sensors.Any(s => s.Id == i.SensorId && s.Kind == SensorKind.Temperature)))
            return CommandResult.UnknownSensor;
        return fan.Enabled ? CommandResult.Accepted : CommandResult.ConsentRequired;
    }

    private static void Assign(Fan fan, FanSetting setting)
    {
        fan.Setting = setting;
        fan.Hysteresis = setting is CurveSetting curve ? new HysteresisFilter(curve.Hysteresis) : null;
        // Un ajuste nuevo es también la forma de reintentar un ventilador con fallos.
        fan.Faulted = false;
        fan.WriteFailures = 0;
        fan.CommandedMode = null;
    }

    private void ReadHardware(DateTimeOffset now)
    {
        _validTemperatures.Clear();
        _sensorHealth.Clear();
        try
        {
            _snapshot = _hardware.Read();
            _readFailed = false;
        }
        catch (Exception)
        {
            // Sin datos nuevos ningún sensor es válido y los ventiladores pasan a modo seguro.
            _snapshot = null;
            if (!_readFailed) Raise(EngineEventCode.ReadFailed);
            _readFailed = true;
        }

        foreach (var sensor in _hardware.Sensors)
        {
            var reading = _snapshot?.Sensors.GetValueOrDefault(sensor.Id);
            if (sensor.Kind != SensorKind.Temperature)
            {
                var valid = reading?.Value is { } v && double.IsFinite(v) && now - reading.Timestamp <= _options.StaleAfter;
                _sensorHealth[sensor.Id] = valid ? SensorHealth.Healthy : SensorHealth.Missing;
                _history.Update(sensor.Id, valid ? reading!.Value : null);
                continue;
            }

            var health = _health.Check(sensor, reading, LoadOf(sensor.Component), now);
            _sensorHealth[sensor.Id] = health;
            var temperature = health == SensorHealth.Healthy ? reading!.Value : null;
            if (temperature is { } t) _validTemperatures[sensor.Id] = t;
            _history.Update(sensor.Id, temperature);
        }
    }

    private double? LoadOf(ComponentKind component)
    {
        var sensor = _hardware.Sensors.FirstOrDefault(s => s.Kind == SensorKind.Load && s.Component == component);
        return sensor is null ? null : _snapshot?.Sensors.GetValueOrDefault(sensor.Id)?.Value;
    }

    private void UpdateCritical(DateTimeOffset now)
    {
        var temperatures = _hardware.Sensors
            .Where(s => IsGuard(s) && _validTemperatures.ContainsKey(s.Id))
            .Select(s => _validTemperatures[s.Id]).ToArray();

        // Sin lecturas no hay prueba de que se haya enfriado: se mantiene el estado anterior.
        if (temperatures.Length == 0) return;
        var hottest = temperatures.Max();

        if (!_critical && hottest >= _options.CriticalTemperature)
        {
            _critical = true;
            Raise(EngineEventCode.CriticalEntered, value: hottest);
        }
        else if (_critical && HasProcessorTemperature() && hottest <= _options.CriticalTemperature - _options.CriticalRelease)
        {
            _critical = false;
            Raise(EngineEventCode.CriticalExited, value: hottest);
        }
    }

    // En la GPU solo cuenta el sensor principal: los puntos calientes superan 90 °C en uso normal.
    private static bool IsGuard(SensorDescriptor sensor) =>
        sensor.Kind == SensorKind.Temperature
        && (sensor.Component == ComponentKind.Cpu || sensor is { Component: ComponentKind.Gpu, IsPrimary: true });

    private bool HasProcessorTemperature() => _hardware.Sensors.Any(s =>
        s is { Kind: SensorKind.Temperature, Component: ComponentKind.Cpu } && _validTemperatures.ContainsKey(s.Id));

    private void RevertIfExpired(Fan fan, DateTimeOffset now)
    {
        if (fan.ConfirmBy is { } limit && now >= limit) RevertPending(fan);
    }

    private void RevertPending(Fan fan)
    {
        if (fan.Confirmed is not { } confirmed) return;
        Assign(fan, confirmed);
        fan.ClearPending();
        Raise(EngineEventCode.ManualChangeReverted, fan.Descriptor.Id);
    }

    /// <summary>Alguien cambió el modo con Fn + Q o con el programa de Lenovo: se respeta en vez de pelear.</summary>
    private void FollowKeyboard(Fan fan)
    {
        if (_snapshot?.Fans.GetValueOrDefault(fan.Descriptor.Id)?.Mode is not { } found) return;
        // Todavía no se pidió nada: en automático no hace falta mandar órdenes, vale el modo que ya tenga la laptop.
        var untouched = fan is { CommandedMode: null, Owned: false, Faulted: false, Setting: AutomaticSetting };
        if (!untouched && (fan.CommandedMode is not { } asked || found == asked || _snapshot.Timestamp <= fan.LastWrite)) return;
        Assign(fan, ModeSetting.For(found));
        fan.ClearPending();
        // Ya está puesto. Al terminar se vuelve a automático, lo haya elegido quien lo haya elegido.
        (fan.CommandedMode, fan.Owned) = (found, fan.Owned || found != FanMode.Automatic);
    }

    /// <summary>El firmware sigue cuidando la temperatura: no hacen falta sensores para elegir un modo.</summary>
    private void DriveMode(Fan fan, DateTimeOffset now)
    {
        if (fan.Faulted)
        {
            Restore(fan);
            return;
        }

        var wanted = fan.Setting is ModeSetting { Choice: var choice } ? choice : FanMode.Automatic;
        // Con demasiado calor no se le pide que haga menos ruido.
        if (_critical && wanted == FanMode.Quiet) wanted = FanMode.Automatic;
        if (fan.CommandedMode == wanted) return;
        try
        {
            fan.Owned = true;
            if (wanted == FanMode.Automatic) _hardware.RestoreAutomatic(fan.Descriptor.Id);
            else _hardware.SetFanMode(fan.Descriptor.Id, wanted);
            (fan.Owned, fan.CommandedMode, fan.LastWrite, fan.WriteFailures) = (wanted != FanMode.Automatic, wanted, now, 0);
            fan.RestoreFailureReported = false;
        }
        catch (Exception)
        {
            Raise(EngineEventCode.WriteFailed, fan.Descriptor.Id);
            if (++fan.WriteFailures < _options.MaximumWriteFailures) return;
            fan.Faulted = true;
            Raise(EngineEventCode.FanFaulted, fan.Descriptor.Id);
            Restore(fan);
        }
    }

    private void Drive(Fan fan, DateTimeOffset now, TimeSpan elapsed)
    {
        if (fan.Faulted)
        {
            Restore(fan);
            return;
        }

        if (_critical)
        {
            if (fan.Run is not null) Abort(fan);
            Write(fan, 100, now);
            return;
        }

        if (fan.Run is { } run)
        {
            Test(fan, run, now, elapsed);
            return;
        }

        if (fan.Setting is AutomaticSetting)
        {
            Restore(fan);
            (fan.SafeMode, fan.HealthySince) = (false, null);
            return;
        }

        var target = ComputeTarget(fan, elapsed);
        if (!UpdateSafeMode(fan, target is not null, now))
        {
            Restore(fan);
            return;
        }

        // Un ventilador detenido se intenta arrancar a máxima velocidad.
        if (fan.Stalled)
        {
            Write(fan, 100, now);
            return;
        }

        var next = Math.Clamp(target!.Value, fan.Floor, 100);
        if (fan.Setting is CurveSetting curve)
        {
            var current = fan.Commanded ?? _snapshot?.Fans.GetValueOrDefault(fan.Descriptor.Id)?.Percent;
            if (current is { } from && double.IsFinite(from))
                next = Math.Clamp(RampLimiter.Step(from, next, elapsed, curve.RampUp, curve.RampDown), fan.Floor, 100);
        }

        Write(fan, next, now);
    }

    private void Test(Fan fan, FanRun run, DateTimeOffset now, TimeSpan elapsed)
    {
        if (!IsCoolEnoughToTest())
        {
            Abort(fan);
            return;
        }

        var rpm = _snapshot?.Fans.GetValueOrDefault(fan.Descriptor.Id)?.Rpm;
        Write(fan, run.Advance(elapsed, rpm), now);
        if (!run.IsFinished) return;
        fan.Run = null;
        if (run.Result is { } result) _measurements[fan.Descriptor.Id] = result;
        Raise(EngineEventCode.RunFinished, fan.Descriptor.Id);
    }

    private void Abort(Fan fan)
    {
        fan.Run = null;
        Raise(EngineEventCode.RunAborted, fan.Descriptor.Id);
        Restore(fan);
    }

    private bool IsCoolEnoughToTest() => HasProcessorTemperature() && _hardware.Sensors
        .Where(s => IsGuard(s) && _validTemperatures.ContainsKey(s.Id)).All(s => _validTemperatures[s.Id] < _options.RunLimit);

    /// <summary>Null cuando faltan datos fiables para decidir.</summary>
    private double? ComputeTarget(Fan fan, TimeSpan elapsed)
    {
        // Sin temperatura del procesador no se puede vigilar el límite crítico, ni siquiera a velocidad fija.
        if (!HasProcessorTemperature()) return null;
        if (fan.Setting is FixedSetting manual) return manual.Percent;

        double? Mix(SensorMix source) => source.Evaluate(id => _validTemperatures.TryGetValue(id, out var t) ? t : null);
        if (fan.Setting is QuietSetting quiet)
        {
            if (Mix(quiet.Source) is not { } now) return null;
            var current = fan.Commanded ?? _snapshot?.Fans.GetValueOrDefault(fan.Descriptor.Id)?.Percent;
            // Sin saber a cuánto gira, se parte de una velocidad media y desde ahí se baja.
            return quiet.Next(current is { } c && double.IsFinite(c) ? c : 60, now, elapsed);
        }

        var curve = (CurveSetting)fan.Setting;
        var mixed = Mix(curve.Source);
        return mixed is { } temperature ? curve.Curve.Evaluate(fan.Hysteresis!.Apply(temperature)) : null;
    }

    /// <returns>True si se puede controlar en este ciclo.</returns>
    private bool UpdateSafeMode(Fan fan, bool dataIsReliable, DateTimeOffset now)
    {
        if (!dataIsReliable)
        {
            fan.HealthySince = null;
            fan.Hysteresis?.Reset();
            if (!fan.SafeMode) Raise(EngineEventCode.SafeModeEntered, fan.Descriptor.Id);
            fan.SafeMode = true;
            return false;
        }

        if (!fan.SafeMode) return true;
        fan.HealthySince ??= now;
        if (now - fan.HealthySince < _options.RecoveryDelay) return false;

        (fan.SafeMode, fan.HealthySince) = (false, null);
        Raise(EngineEventCode.SafeModeExited, fan.Descriptor.Id);
        return true;
    }

    private void CheckRotation(Fan fan, DateTimeOffset now)
    {
        // Con el firmware al mando, 0 RPM puede ser normal en equipos que detienen el ventilador en reposo.
        if (fan.Run is not null || !fan.Descriptor.ReportsRpm || !fan.Owned || fan.Commanded is null || _snapshot is null)
        {
            fan.ClearStall();
            return;
        }

        var rpm = _snapshot.Fans.GetValueOrDefault(fan.Descriptor.Id)?.Rpm;
        if (rpm is null)
        {
            if (!fan.RpmUnknown) Raise(EngineEventCode.FanSpeedUnknown, fan.Descriptor.Id);
            fan.RpmUnknown = true;
            return;
        }

        fan.RpmUnknown = false;
        if (rpm > 0)
        {
            if (fan.Stalled) Raise(EngineEventCode.FanRecovered, fan.Descriptor.Id, rpm);
            fan.ClearStall();
            return;
        }

        fan.ZeroRpmSince ??= now;
        if (fan.Stalled || now - fan.ZeroRpmSince < _options.StallAfter) return;
        fan.Stalled = true;
        Raise(EngineEventCode.FanStalled, fan.Descriptor.Id);
    }

    private void Write(Fan fan, double percent, DateTimeOffset now)
    {
        if (fan.Commanded == percent && now - fan.LastWrite < _options.RefreshInterval) return;

        try
        {
            // Se marca antes de escribir: si la llamada falla a medias, igual hay que restaurar.
            fan.Owned = true;
            _hardware.SetFanPercent(fan.Descriptor.Id, percent);
            (fan.Commanded, fan.LastWrite, fan.WriteFailures) = (percent, now, 0);
            fan.RestoreFailureReported = false;
        }
        catch (Exception)
        {
            Raise(EngineEventCode.WriteFailed, fan.Descriptor.Id, percent);
            if (++fan.WriteFailures < _options.MaximumWriteFailures) return;
            fan.Faulted = true;
            Raise(EngineEventCode.FanFaulted, fan.Descriptor.Id);
            Restore(fan);
        }
    }

    /// <summary>Devuelve el control al firmware. Si no es posible, pide el 100 % y reintenta en el próximo ciclo.</summary>
    private void Restore(Fan fan)
    {
        if (!fan.Owned) return;
        try
        {
            _hardware.RestoreAutomatic(fan.Descriptor.Id);
            (fan.Owned, fan.Commanded, fan.CommandedMode, fan.RestoreFailureReported) = (false, null, null, false);
            fan.ClearStall();
        }
        catch (Exception)
        {
            if (!fan.RestoreFailureReported) Raise(EngineEventCode.RestoreFailed, fan.Descriptor.Id);
            fan.RestoreFailureReported = true;
            if (fan.Descriptor.HasModes) return;
            try
            {
                _hardware.SetFanPercent(fan.Descriptor.Id, 100);
                fan.Commanded = 100;
            }
            catch (Exception)
            {
                // Ya se avisó con RestoreFailed. El ventilador sigue marcado como propio para reintentar.
            }
        }
    }

    private EngineState BuildState(DateTimeOffset now) => new(
        now,
        [.. _hardware.Sensors.Select(s => new SensorStatus(
            s,
            _history.Statistics.GetValueOrDefault(s.Id)?.Current,
            _sensorHealth.GetValueOrDefault(s.Id, SensorHealth.Missing),
            _history.Statistics.GetValueOrDefault(s.Id)))],
        [.. _fans.Values.Select(f =>
        {
            var reading = _snapshot?.Fans.GetValueOrDefault(f.Descriptor.Id);
            return new FanStatus(
                f.Descriptor, f.Descriptor.ReportsRpm ? reading?.Rpm : null, reading?.Percent,
                f.Commanded, StateOf(f), f.Stalled,
                f.ConfirmBy is { } limit ? TimeSpan.FromTicks(Math.Max(0, (limit - now).Ticks)) : null,
                f.Run is { } run ? new FanRunStatus(run.Kind, run.Progress) : null, f.CommandedMode ?? reading?.Mode);
        })],
        _critical, _suspended);

    private FanControlState StateOf(Fan fan)
    {
        if (!fan.Enabled) return FanControlState.ReadOnly;
        if (fan.Faulted) return FanControlState.Faulted;
        if (_suspended) return FanControlState.Firmware;
        if (_critical && fan.Setting is not ModeSetting { Choice: FanMode.Performance }) return FanControlState.Critical;
        if (fan.SafeMode) return FanControlState.SafeMode;
        if (fan.ConfirmBy is not null) return FanControlState.AwaitingConfirmation;
        return fan.Owned ? FanControlState.Controlled : FanControlState.Firmware;
    }

    private void Raise(EngineEventCode code, string? target = null, double? value = null)
    {
        try
        {
            EventRaised?.Invoke(new EngineEvent(_clock.GetUtcNow(), code, target, value));
        }
        catch (Exception)
        {
            // Un fallo de quien escucha los avisos nunca debe interrumpir las protecciones.
        }
    }
}
