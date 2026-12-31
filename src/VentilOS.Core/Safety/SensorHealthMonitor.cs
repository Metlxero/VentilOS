using VentilOS.Core.Hardware;

namespace VentilOS.Core.Safety;

public enum SensorHealth { Healthy, Missing, Stale, Impossible, Frozen }

/// <summary>Decide si se puede confiar en cada sensor de temperatura.</summary>
public sealed class SensorHealthMonitor(SafetyOptions options)
{
    // 0 °C o menos es la respuesta típica de un sensor que falla, no una temperatura de trabajo.
    private const double LowestPlausible = 1;
    private const double HighestPlausible = 125;

    private sealed class History
    {
        public double Value;
        public DateTimeOffset Since;
        public double LowestLoad;
        public double HighestLoad;
    }

    private readonly Dictionary<string, History> _history = [];

    /// <param name="load">Uso del componente de 0 a 100, o null si no se conoce.</param>
    public SensorHealth Check(SensorDescriptor sensor, SensorReading? reading, double? load, DateTimeOffset now)
    {
        if (reading?.Value is not { } value) return Forget(sensor.Id, SensorHealth.Missing);
        if (!(value is >= LowestPlausible and <= HighestPlausible)) return Forget(sensor.Id, SensorHealth.Impossible);
        if (now - reading.Timestamp > options.StaleAfter) return SensorHealth.Stale;

        if (!_history.TryGetValue(sensor.Id, out var history) || history.Value != value)
        {
            _history[sensor.Id] = new History
            {
                Value = value, Since = now, LowestLoad = load ?? double.MaxValue, HighestLoad = load ?? double.MinValue,
            };
            return SensorHealth.Healthy;
        }

        if (load is { } l)
        {
            history.LowestLoad = Math.Min(history.LowestLoad, l);
            history.HighestLoad = Math.Max(history.HighestLoad, l);
        }

        // Un valor constante en reposo es normal: solo es sospechoso si la carga varió.
        var frozen = now - history.Since >= options.FrozenAfter
                     && history.HighestLoad - history.LowestLoad >= options.FrozenLoadSwing;
        return frozen ? SensorHealth.Frozen : SensorHealth.Healthy;
    }

    public void Reset() => _history.Clear();

    private SensorHealth Forget(string id, SensorHealth health)
    {
        _history.Remove(id);
        return health;
    }
}
