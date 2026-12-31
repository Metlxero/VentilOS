namespace VentilOS.Core.Safety;

/// <summary>
/// Restaura el control automático si deja de recibir latidos. Debe vivir en un proceso
/// distinto al del servicio. No protege si ambos procesos mueren o si Windows se congela.
/// </summary>
public sealed class HeartbeatWatchdog(TimeProvider clock, TimeSpan timeout, Action restore)
{
    private readonly Lock _gate = new();
    private DateTimeOffset _lastBeat = clock.GetUtcNow();
    private bool _restored;

    public void Beat()
    {
        lock (_gate)
        {
            _lastBeat = clock.GetUtcNow();
            _restored = false;
        }
    }

    /// <returns>True si en esta comprobación se restauró el control.</returns>
    public bool Check()
    {
        lock (_gate)
        {
            if (_restored || clock.GetUtcNow() - _lastBeat < timeout) return false;
            // Si restore falla, _restored sigue en false y se reintenta en la próxima comprobación.
            restore();
            _restored = true;
            return true;
        }
    }
}
