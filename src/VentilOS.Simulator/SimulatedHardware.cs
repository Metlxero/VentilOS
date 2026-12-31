using VentilOS.Core.Hardware;

namespace VentilOS.Simulator;

/// <summary>Hardware falso con un modelo térmico simple y fallos que se activan a voluntad.</summary>
public sealed class SimulatedHardware(SimulatedMachine machine, SimulatedClock clock) : IHardwareProvider
{
    private const double Ambient = 25;
    private const double MaximumRpm = 2400;

    private sealed class FanState
    {
        public double Percent = 30;
        public bool Automatic = true;
        public bool Blocked;
        public FanMode Mode;
    }

    private readonly Dictionary<string, FanState> _fans = machine.Fans.ToDictionary(f => f.Id, _ => new FanState());
    private readonly Dictionary<string, double?> _overrides = [];
    private readonly Dictionary<string, SensorReading> _stale = [];
    private readonly Dictionary<string, double?> _lastValues = [];
    private DateTimeOffset _lastUpdate = clock.GetUtcNow();
    private double _cpu = 45, _gpu = 40, _disk = 34, _ram = 36;

    public string Name => "Simulador";
    public IReadOnlyList<SensorDescriptor> Sensors => machine.Sensors;
    public IReadOnlyList<FanDescriptor> Fans => machine.Fans;

    /// <summary>Uso del equipo, de 0 a 100.</summary>
    public double Load { get; set; } = 10;

    public bool FailReads { get; set; }
    public bool FailWrites { get; set; }
    public bool FailRestore { get; set; }

    /// <summary>Todas las escrituras recibidas, para comprobar qué hizo el programa.</summary>
    public List<(string FanId, double Percent)> Writes { get; } = [];

    public bool IsAutomatic(string fanId) => _fans[fanId].Automatic;
    public double PercentOf(string fanId) => _fans[fanId].Percent;

    /// <summary>Fuerza un valor, incluidos los imposibles.</summary>
    public void SetSensor(string id, double value) => _overrides[id] = value;

    public void RemoveSensor(string id) => _overrides[id] = null;

    /// <summary>El sensor repite su último valor, pero dice que es reciente.</summary>
    public void FreezeSensor(string id) => _overrides[id] = _lastValues.GetValueOrDefault(id);

    /// <summary>El sensor deja de actualizarse y conserva la hora de su última lectura.</summary>
    public void StopSensor(string id) => _stale[id] = new SensorReading(_lastValues.GetValueOrDefault(id), clock.GetUtcNow());

    public void RepairSensor(string id)
    {
        _overrides.Remove(id);
        _stale.Remove(id);
    }

    public void BlockFan(string id, bool blocked = true) => _fans[id].Blocked = blocked;

    public HardwareSnapshot Read()
    {
        Advance();
        if (FailReads) throw new IOException("Fallo de lectura simulado.");

        var now = clock.GetUtcNow();
        var sensors = new Dictionary<string, SensorReading>();
        foreach (var sensor in machine.Sensors)
        {
            var value = _overrides.TryGetValue(sensor.Id, out var forced) ? forced : ValueOf(sensor.Id);
            _lastValues[sensor.Id] = value;
            sensors[sensor.Id] = _stale.TryGetValue(sensor.Id, out var stopped) ? stopped : new SensorReading(value, now);
        }

        return new HardwareSnapshot(now, sensors, machine.Fans.ToDictionary(f => f.Id, f =>
        {
            var state = _fans[f.Id];
            double rpm = state.Blocked ? 0 : Math.Round(state.Percent / 100 * MaximumRpm);
            // Estas laptops solo informan centenas.
            if (f.HasModes) return new FanReading(f.ReportsRpm ? Math.Round(rpm / 100) * 100 : null, null, state.Mode);
            return new FanReading(f.ReportsRpm ? rpm : null, Math.Round(state.Percent, 1));
        }));
    }

    public void SetFanPercent(string fanId, double percent)
    {
        if (FailWrites) throw new IOException("Fallo de escritura simulado.");
        var fan = _fans[fanId];
        (fan.Percent, fan.Automatic) = (percent, false);
        Writes.Add((fanId, percent));
    }

    public List<FanMode> ModeWrites { get; } = [];
    public FanMode ModeOf(string fanId) => _fans[fanId].Mode;

    /// <summary>Como si alguien pulsara Fn + Q.</summary>
    public void PressModeKey(string fanId, FanMode mode) => _fans[fanId].Mode = mode;

    public void SetFanMode(string fanId, FanMode mode)
    {
        if (FailWrites) throw new IOException("Fallo de escritura simulado.");
        _fans[fanId].Mode = mode;
        ModeWrites.Add(mode);
    }

    public void RestoreAutomatic(string fanId)
    {
        if (FailRestore) throw new IOException("Fallo al restaurar simulado.");
        (_fans[fanId].Automatic, _fans[fanId].Mode) = (true, FanMode.Automatic);
    }

    private void Advance()
    {
        var now = clock.GetUtcNow();
        for (var seconds = (now - _lastUpdate).TotalSeconds; seconds > 0; seconds--)
        {
            var step = Math.Min(1, seconds);
            foreach (var fan in _fans.Values.Where(f => f.Automatic)) fan.Percent = Math.Clamp((_cpu - 30) * fan.Mode switch { FanMode.Quiet => 1.1, FanMode.Performance => 2.4, _ => 1.6 }, 25, 100);

            var airflow = _fans.Values.Select(f => f.Blocked ? 0 : f.Percent).DefaultIfEmpty(30).Average() / 100;
            _cpu = Approach(_cpu, Ambient + 12 + Load * (0.95 - 0.6 * airflow), step / 12);
            _gpu = Approach(_gpu, Ambient + 10 + Load * (0.8 - 0.45 * airflow), step / 20);
            _disk = Approach(_disk, Ambient + 8 + Load * 0.08, step / 120);
            _ram = Approach(_ram, Ambient + 10 + Load * 0.15, step / 60);
        }

        _lastUpdate = now;
    }

    private static double Approach(double value, double target, double rate) => value + (target - value) * Math.Min(1, rate);

    private double? ValueOf(string id) => id switch
    {
        "cpu.package" => Math.Round(_cpu, 2),
        "cpu.core1" => Math.Round(_cpu - 1.5, 2),
        "cpu.core2" => Math.Round(_cpu - 3, 2),
        "gpu" => Math.Round(_gpu, 2),
        "disk" => Math.Round(_disk, 2),
        "ram" => Math.Round(_ram, 2),
        "cpu.load" => Load,
        "cpu.power" => Math.Round(8 + Load * 0.5, 1),
        _ => null,
    };
}
