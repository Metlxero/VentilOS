namespace VentilOS.Core.Monitoring;

public enum ThermalPhase { Resting, Working, Finished, TooHot, NoReadings }

/// <param name="Temperatures">Una lectura cada <see cref="ThermalTest.Step"/>, desde que empieza el trabajo.</param>
/// <param name="Final">Promedio del último medio minuto.</param>
public sealed record ThermalResult(DateTimeOffset Date, double Rest, double Peak, double Final, double? Rpm, IReadOnlyList<double> Temperatures);

/// <summary>
/// Mide cuánto se calienta el procesador con trabajo intenso durante tres minutos. Solo mide: el trabajo
/// lo pone quien la usa, y tiene que parar en cuanto deje de estar en <see cref="ThermalPhase.Working"/>.
/// </summary>
public sealed class ThermalTest(double criticalTemperature)
{
    public static readonly TimeSpan Rest = TimeSpan.FromSeconds(30), Work = TimeSpan.FromMinutes(3), Step = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Average = TimeSpan.FromSeconds(30), Blind = TimeSpan.FromSeconds(5);
    private const double Margin = 3;

    private readonly List<(TimeSpan At, double Temperature, double? Rpm)> _samples = [];
    private DateTimeOffset? _started, _seen;

    public ThermalPhase Phase { get; private set; } = ThermalPhase.Resting;
    public double Progress { get; private set; }
    public ThermalResult? Result { get; private set; }

    public void Update(DateTimeOffset now, double? temperature, double? rpm)
    {
        if (Phase is not (ThermalPhase.Resting or ThermalPhase.Working)) return;
        _started ??= now;
        _seen ??= now;
        if (temperature is not { } value)
        {
            // Sin temperatura no hay forma de saber cuándo parar.
            if (now - _seen > Blind) Phase = ThermalPhase.NoReadings;
            return;
        }

        _seen = now;
        if (value >= criticalTemperature - Margin)
        {
            Phase = ThermalPhase.TooHot;
            return;
        }

        var elapsed = now - _started.Value;
        _samples.Add((elapsed, value, rpm));
        Progress = Math.Min(1, elapsed / (Rest + Work));
        Phase = elapsed < Rest ? ThermalPhase.Resting : ThermalPhase.Working;
        if (elapsed < Rest + Work) return;

        var work = _samples.Where(s => s.At >= Rest).ToArray();
        var end = work.Where(s => s.At >= Rest + Work - Average).ToArray();
        var rest = _samples.Where(s => s.At < Rest).ToArray();
        // Tras una suspensión, el reloj salta y no hay medidas de la prueba.
        if (rest.Length == 0 || work.Length < Work / Step)
        {
            Phase = ThermalPhase.NoReadings;
            return;
        }

        var steps = new List<double>();
        for (var at = Rest; at <= Rest + Work; at += Step) steps.Add(Math.Round(work.MinBy(s => (s.At - at).Duration()).Temperature, 1));
        Phase = ThermalPhase.Finished;
        Result = new ThermalResult(now, Math.Round(rest.Average(s => s.Temperature), 1), Math.Round(work.Max(s => s.Temperature), 1),
            Math.Round(end.Average(s => s.Temperature), 1), end.Average(s => s.Rpm) is { } speed ? Math.Round(speed) : null, steps);
    }
}

public enum Hint { HotAtRest, QuickRise, HotterThanBefore, SlowerFan, CoolerThanBefore, NothingUnusual }

/// <summary>
/// Indicios a partir de pruebas térmicas. Los límites son aproximados y cada equipo es distinto: el
/// texto que los acompaña habla siempre de posibilidades.
/// </summary>
public static class Diagnosis
{
    private const double WarmRest = 65, Jump = 30, Change = 6, SpeedLoss = 0.85;

    public static IReadOnlyList<Hint> Read(ThermalResult now, ThermalResult? before)
    {
        var hints = new List<Hint>();
        if (now.Rest >= WarmRest) hints.Add(Hint.HotAtRest);
        // Un salto casi instantáneo indica que el calor no pasa bien del procesador al disipador.
        if (now.Temperatures.Take(3).Max() - now.Rest >= Jump) hints.Add(Hint.QuickRise);
        if (before is not null)
        {
            var sameSpeed = now.Rpm is null || before.Rpm is null || now.Rpm >= before.Rpm * SpeedLoss;
            if (!sameSpeed && now.Final >= before.Final) hints.Add(Hint.SlowerFan);
            if (now.Final - before.Final >= Change && sameSpeed) hints.Add(Hint.HotterThanBefore);
            if (before.Final - now.Final >= Change) hints.Add(Hint.CoolerThanBefore);
        }

        return hints.Count == 0 ? [Hint.NothingUnusual] : hints;
    }
}
