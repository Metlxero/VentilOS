namespace VentilOS.Core.Hardware;

public sealed record SensorStatistics(double? Current, double Minimum, double Maximum);

/// <summary>Valor actual, mínimo y máximo de cada sensor desde que empezó la sesión.</summary>
public sealed class SensorHistory
{
    private readonly Dictionary<string, SensorStatistics> _statistics = [];

    public IReadOnlyDictionary<string, SensorStatistics> Statistics => _statistics;

    public void Update(string sensorId, double? validValue)
    {
        _statistics.TryGetValue(sensorId, out var previous);
        if (validValue is not { } value)
        {
            if (previous is not null) _statistics[sensorId] = previous with { Current = null };
            return;
        }

        _statistics[sensorId] = previous is null
            ? new SensorStatistics(value, value, value)
            : new SensorStatistics(value, Math.Min(previous.Minimum, value), Math.Max(previous.Maximum, value));
    }

    public void Reset() => _statistics.Clear();
}
