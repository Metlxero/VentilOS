using System.Globalization;
using System.Text;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Safety;

namespace VentilOS.Core.Monitoring;

/// <param name="Unit">"°C" o "RPM", o "%" si el equipo no informa RPM.</param>
public sealed record HistorySeries(string Id, string Name, string Unit);

public readonly record struct HistoryPoint(DateTimeOffset Time, double? Value);

/// <summary>Últimas 24 horas de temperaturas y ventiladores, en memoria. No se guarda en el disco.</summary>
public sealed class History
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(10);
    private const int Capacity = 24 * 360;

    private readonly Queue<(DateTimeOffset Time, double?[] Values)> _rows = [];
    private DateTimeOffset _last;

    public IReadOnlyList<HistorySeries> Series { get; private set; } = [];

    /// <returns>Falso si todavía no tocaba anotar.</returns>
    public bool Add(EngineState state, Func<FanDescriptor, string>? fanName = null, Func<SensorDescriptor, string>? sensorName = null)
    {
        if (state.Sensors.Count + state.Fans.Count == 0) return false;
        // Un reloj que retrocede no debe dejar el historial detenido.
        if (state.Timestamp - _last < Every && state.Timestamp >= _last) return false;
        // Un modo no es un número: no hay nada que dibujar.
        var fans = state.Fans.Where(f => !f.Fan.HasModes || f.Fan.ReportsRpm);
        HistorySeries[] series =
        [
            .. state.Sensors.Where(s => s.Sensor.Kind == SensorKind.Temperature).Select(s => new HistorySeries(s.Sensor.Id, sensorName?.Invoke(s.Sensor) ?? s.Sensor.Name, "°C")),
            .. fans.Select(f => new HistorySeries(f.Fan.Id, fanName?.Invoke(f.Fan) ?? f.Fan.Name, f.Fan.ReportsRpm ? "RPM" : "%")),
        ];
        // Otro equipo, u otros componentes: los valores anteriores ya no corresponden.
        if (!series.Select(s => s.Id).SequenceEqual(Series.Select(s => s.Id))) _rows.Clear();
        (Series, _last) = (series, state.Timestamp);
        _rows.Enqueue((state.Timestamp,
        [
            .. state.Sensors.Where(s => s.Sensor.Kind == SensorKind.Temperature).Select(s => s.Health == SensorHealth.Healthy ? s.Value : null),
            .. fans.Select(f => f.Fan.ReportsRpm ? f.Rpm : f.Percent),
        ]));
        if (_rows.Count > Capacity) _rows.Dequeue();
        return true;
    }

    public IReadOnlyList<HistoryPoint> Read(string id, TimeSpan range)
    {
        var index = Series.ToList().FindIndex(s => s.Id == id);
        return index < 0 ? [] : [.. _rows.Where(r => _last - r.Time <= range).Select(r => new HistoryPoint(r.Time, r.Values[index]))];
    }

    /// <summary>Separado por comas y con punto decimal, como manda el formato.</summary>
    public string ToCsv()
    {
        // Una hoja de cálculo ejecutaría como fórmula un nombre que empiece por estos signos.
        static string Cell(string text) => "\"" + (text.Length > 0 && "=+-@".Contains(text[0]) ? "'" : "") + text.Replace("\"", "\"\"") + "\"";
        var csv = new StringBuilder("\"fecha\"");
        foreach (var series in Series) csv.Append(',').Append(Cell($"{series.Name} ({series.Unit})"));
        foreach (var (time, values) in _rows)
        {
            csv.Append('\n').Append(time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            foreach (var value in values) csv.Append(',').Append(value?.ToString("0.#", CultureInfo.InvariantCulture));
        }

        return csv.Append('\n').ToString();
    }
}
