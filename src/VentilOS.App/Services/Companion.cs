using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Monitoring;

namespace VentilOS.App.Services;

/// <summary>
/// Lo que la aplicación hace por su cuenta mientras está abierta o junto al reloj: historial, avisos,
/// cambios automáticos de perfil, prueba térmica y complementos.
/// </summary>
public sealed class Companion : IDisposable
{
    private const int KeptTests = 6;
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5), PluginEvery = TimeSpan.FromSeconds(5);

    private readonly ControlService _service;
    private readonly IDesktop _desktop;
    private readonly Action<Action> _onScreen;
    private readonly Core.Automation.ProfileRules _rules = new();
    private readonly TemperatureAlert _alert = new();
    private IDisposable? _load;
    private DateTimeOffset _looked, _asked;

    /// <param name="onScreen">Ejecuta algo en el hilo de la interfaz.</param>
    public Companion(ControlService service, string folder, IDesktop? desktop = null, Action<Action>? onScreen = null)
    {
        (_service, _desktop, _onScreen) = (service, desktop ?? new Desktop(TimeProvider.System), onScreen ?? (a => a()));
        Plugins = new PluginHost(Path.Combine(folder, "Complementos"), profile => _onScreen(() => AskFromPlugin(profile)));
        Plugins.Use(service.Config.EnabledPlugins);
        service.Updated += Update;
    }

    public History History { get; } = new();
    public PluginHost Plugins { get; }
    public ThermalTest? Test { get; private set; }

    /// <summary>El procesador lleva un rato por encima del límite elegido.</summary>
    public event Action<double>? Hot;

    public static double? Processor(EngineState state) => state.Sensors
        .FirstOrDefault(s => s.Sensor is { Component: ComponentKind.Cpu, Kind: SensorKind.Temperature, IsPrimary: true })?.Value;

    public void StartTest()
    {
        if (Test is { Phase: ThermalPhase.Resting or ThermalPhase.Working }) return;
        Test = new ThermalTest(_service.Config.CriticalTemperature);
    }

    public void StopTest()
    {
        Test = null;
        StopLoad();
    }

    public void AllowPlugin(Plugin plugin, bool allowed)
    {
        var plugins = _service.Config.EnabledPlugins.Where(p => p.Key != plugin.Id).ToDictionary();
        if (allowed) plugins[plugin.Id] = plugin.Hash;
        _service.Save(_service.Config with { EnabledPlugins = plugins });
        Plugins.Use(plugins);
    }

    public void Dispose()
    {
        _service.Updated -= Update;
        StopTest();
        Plugins.Dispose();
        if (_rules.Stop(_service.Config.ActiveProfileId) is { } previous) _service.Apply(previous);
    }

    private void Update()
    {
        var state = _service.State;
        if (_service.Link != Core.Ipc.FeedStatus.Connected || state.Sensors.Count + state.Fans.Count == 0)
        {
            if (Test is not null) StopTest();
            return;
        }

        var temperature = Processor(state);
        if (History.Add(state, _service.FanName, _service.SensorName)) SendToPlugins(state);
        if (_service.Config.AlertTemperature is { } limit && _alert.Update(state.Timestamp, temperature, limit)) Hot?.Invoke(temperature!.Value);
        UpdateTest(state, temperature);
        // El motor informa del estado también al recibir una orden: se evita volver a entrar aquí.
        if (state.Timestamp - _looked < LookEvery && state.Timestamp >= _looked) return;
        _looked = state.Timestamp;
        var rules = _service.Config.Rules;
        if (!_service.HasPermission || Test is not null) return;
        var now = _desktop.Look(rules.Any(r => r.Kind == Core.Automation.RuleKind.Program));
        if (_rules.Update(rules, now, _service.Config.ActiveProfileId) is { } profile) _service.Apply(profile);
    }

    private void UpdateTest(EngineState state, double? temperature)
    {
        if (Test is not { Phase: ThermalPhase.Resting or ThermalPhase.Working } test) return;
        test.Update(state.Timestamp, temperature, state.Fans.FirstOrDefault()?.Rpm);
        if (test.Phase == ThermalPhase.Working && _load is null)
        {
            _load = _service.Simulation is { } simulation ? new SimulatedLoad(simulation) : new CpuLoad();
        }
        else if (test.Phase is not (ThermalPhase.Resting or ThermalPhase.Working))
        {
            StopLoad();
            if (test.Result is { } result)
                _service.Save(_service.Config with { ThermalResults = [.. _service.Config.ThermalResults.TakeLast(KeptTests - 1), result] });
        }
    }

    private void StopLoad()
    {
        _load?.Dispose();
        _load = null;
    }

    private void SendToPlugins(EngineState state) => Plugins.Send(new
    {
        Profile = _service.Config.ActiveProfileId,
        Sensors = state.Sensors.Select(s => new { s.Sensor.Name, Kind = s.Sensor.Kind.ToString(), s.Value }),
        Fans = state.Fans.Select(f => new { f.Fan.Name, f.Rpm, f.Percent }),
    });

    private void AskFromPlugin(string profile)
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _asked < PluginEvery || !_service.HasPermission || profile == _service.Config.ActiveProfileId) return;
        _asked = now;
        _service.Apply(profile);
    }

    private sealed class SimulatedLoad : IDisposable
    {
        private readonly Simulator.SimulatedHardware _hardware;
        private readonly double _before;

        public SimulatedLoad(Simulator.SimulatedHardware hardware)
        {
            (_hardware, _before) = (hardware, hardware.Load);
            hardware.Load = 100;
        }

        public void Dispose() => _hardware.Load = _before;
    }
}
