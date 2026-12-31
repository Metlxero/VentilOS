namespace VentilOS.Core.Control;

/// <summary>Sigue las subidas al instante y las bajadas solo cuando superan la banda.</summary>
public sealed class HysteresisFilter(double band)
{
    private double? _held;

    public double Apply(double temperature)
    {
        if (_held is not { } held || temperature > held) _held = temperature;
        else if (temperature < held - band) _held = temperature + band;
        return _held.Value;
    }

    public void Reset() => _held = null;
}

/// <summary>Limita cuántos puntos porcentuales por segundo puede cambiar la velocidad.</summary>
public static class RampLimiter
{
    public static double Step(double current, double target, TimeSpan elapsed, double upPerSecond, double downPerSecond)
    {
        var seconds = Math.Max(0, elapsed.TotalSeconds);
        return target >= current
            ? Math.Min(target, current + upPerSecond * seconds)
            : Math.Max(target, current - downPerSecond * seconds);
    }
}
