namespace VentilOS.Core.Control;

public enum FanRunKind
{
    /// <summary>Sube un ventilador al máximo unos segundos para reconocerlo por el ruido.</summary>
    Identify,
    /// <summary>Mide a qué porcentaje se detiene, a cuál arranca y sus RPM máximas.</summary>
    Calibrate,
}

/// <param name="StopPercent">Null si nunca se detuvo.</param>
public sealed record FanMeasurement(double StartPercent, double? StopPercent, double MaximumRpm);

/// <param name="Progress">De 0 a 1.</param>
public sealed record FanRunStatus(FanRunKind Kind, double Progress);

/// <summary>Secuencia de prueba de un ventilador. No toca el hardware: solo dice qué velocidad pedir.</summary>
public sealed class FanRun(FanRunKind kind)
{
    private const double Step = 5;
    private const double FirstDown = 60;
    private static readonly TimeSpan FullSpeed = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(4);

    private enum Phase { Full, Down, Up }

    private Phase _phase = Phase.Full;
    private double _percent = 100;
    private TimeSpan _waited;
    private double _maximumRpm;
    private double? _stop;

    public FanRunKind Kind => kind;
    public bool IsFinished { get; private set; }
    public FanMeasurement? Result { get; private set; }

    public double Progress => IsFinished ? 1 : _phase switch
    {
        Phase.Full => kind == FanRunKind.Identify ? Math.Min(1, _waited / FullSpeed) : 0.2 * Math.Min(1, _waited / FullSpeed),
        Phase.Down => 0.2 + 0.6 * (FirstDown - _percent) / FirstDown,
        _ => 0.8 + 0.2 * _percent / 100,
    };

    /// <summary>Avanza la secuencia y devuelve la velocidad que toca.</summary>
    public double Advance(TimeSpan elapsed, double? rpm)
    {
        _waited += elapsed;
        if (_phase == Phase.Full)
        {
            _maximumRpm = Math.Max(_maximumRpm, rpm ?? 0);
            if (_waited < FullSpeed) return _percent;
            // Sin RPM no hay nada que medir: calibrar termina sin resultado.
            if (kind == FanRunKind.Identify || _maximumRpm <= 0) return Finish(null);
            return Move(Phase.Down, FirstDown);
        }

        if (_waited < Settle) return _percent;
        // Un ciclo sin dato no es un ventilador detenido.
        if (rpm is null) return _percent;
        if (_phase == Phase.Down)
        {
            if (rpm > 0) return _percent > 0 ? Move(Phase.Down, _percent - Step) : Finish(new FanMeasurement(0, null, _maximumRpm));
            _stop = _percent;
            return Move(Phase.Up, _percent + Step);
        }

        if (rpm > 0) return Finish(new FanMeasurement(_percent, _stop, _maximumRpm));
        return _percent < 100 ? Move(Phase.Up, Math.Min(100, _percent + Step)) : Finish(null);
    }

    private double Move(Phase phase, double percent)
    {
        (_phase, _percent, _waited) = (phase, percent, TimeSpan.Zero);
        return percent;
    }

    private double Finish(FanMeasurement? result)
    {
        (IsFinished, Result) = (true, result);
        return 100;
    }
}
