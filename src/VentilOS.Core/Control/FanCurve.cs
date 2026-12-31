using System.Text.Json.Serialization;

namespace VentilOS.Core.Control;

public sealed record CurvePoint(double Temperature, double Percent);

/// <summary>Curva temperatura-velocidad con interpolación lineal. Nunca baja la velocidad al subir la temperatura.</summary>
public sealed class FanCurve
{
    public const int MaximumPoints = 16;
    public const double MaximumTemperature = 110;

    [JsonConstructor]
    public FanCurve(IReadOnlyList<CurvePoint> points)
    {
        if (points is null || points.Count is < 2 or > MaximumPoints)
            throw new ArgumentException($"La curva necesita entre 2 y {MaximumPoints} puntos.", nameof(points));

        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i] ?? throw new ArgumentException("La curva contiene un punto vacío.", nameof(points));
            if (!(point.Temperature is >= 0 and <= MaximumTemperature) || !(point.Percent is >= 0 and <= 100))
                throw new ArgumentException($"El punto {i + 1} está fuera de rango.", nameof(points));
            if (i == 0) continue;
            if (point.Temperature <= points[i - 1].Temperature)
                throw new ArgumentException("Las temperaturas deben ir en aumento.", nameof(points));
            if (point.Percent < points[i - 1].Percent)
                throw new ArgumentException("La velocidad no puede bajar al subir la temperatura.", nameof(points));
        }

        Points = [.. points];
    }

    public IReadOnlyList<CurvePoint> Points { get; }

    public double Evaluate(double temperature)
    {
        if (temperature <= Points[0].Temperature) return Points[0].Percent;
        for (var i = 1; i < Points.Count; i++)
        {
            var high = Points[i];
            if (temperature > high.Temperature) continue;
            var low = Points[i - 1];
            var ratio = (temperature - low.Temperature) / (high.Temperature - low.Temperature);
            return low.Percent + ratio * (high.Percent - low.Percent);
        }

        return Points[^1].Percent;
    }
}
