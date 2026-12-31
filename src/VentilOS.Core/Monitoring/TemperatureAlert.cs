namespace VentilOS.Core.Monitoring;

/// <summary>Avisa si la temperatura se mantiene alta, sin repetir el aviso a cada momento.</summary>
public sealed class TemperatureAlert
{
    private static readonly TimeSpan Held = TimeSpan.FromSeconds(10), Quiet = TimeSpan.FromMinutes(10);
    private DateTimeOffset? _since, _told;

    public bool Update(DateTimeOffset now, double? temperature, double limit)
    {
        if (temperature is not { } value || value < limit)
        {
            _since = null;
            return false;
        }

        _since ??= now;
        if (now - _since < Held || now - _told < Quiet) return false;
        _told = now;
        return true;
    }
}
