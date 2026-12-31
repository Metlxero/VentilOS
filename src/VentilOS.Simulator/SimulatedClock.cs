namespace VentilOS.Simulator;

/// <summary>Reloj que solo avanza cuando se le pide. Permite probar minutos en milisegundos.</summary>
public sealed class SimulatedClock : TimeProvider
{
    private DateTimeOffset _now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan time) => _now += time;
}
