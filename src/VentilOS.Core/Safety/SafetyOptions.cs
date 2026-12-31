namespace VentilOS.Core.Safety;

/// <summary>Límites de protección. La temperatura crítica se puede ajustar solo dentro de un rango seguro.</summary>
public sealed record SafetyOptions
{
    public const double LowestCritical = 70;
    public const double HighestCritical = 95;
    public const double MinimumPumpPercent = 50;

    private readonly double _criticalTemperature = 90;

    public double CriticalTemperature
    {
        get => _criticalTemperature;
        init => _criticalTemperature = double.IsFinite(value)
            ? Math.Clamp(value, LowestCritical, HighestCritical)
            : 90;
    }

    /// <summary>Grados que debe bajar para salir del estado crítico.</summary>
    public double CriticalRelease { get; init; } = 5;

    /// <summary>Un cambio manual se revierte si no se confirma en este tiempo.</summary>
    public TimeSpan ConfirmationTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Por encima de esto no se empieza ni se sigue una prueba de ventilador.</summary>
    public double RunLimit { get; init; } = 75;

    public TimeSpan StaleAfter { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Un valor idéntico durante este tiempo es sospechoso si además la carga cambió mucho.</summary>
    public TimeSpan FrozenAfter { get; init; } = TimeSpan.FromSeconds(60);

    public double FrozenLoadSwing { get; init; } = 40;

    /// <summary>Tiempo con sensores sanos antes de volver a controlar.</summary>
    public TimeSpan RecoveryDelay { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Tiempo a 0 RPM, con velocidad ordenada, para declarar detenido un ventilador.</summary>
    public TimeSpan StallAfter { get; init; } = TimeSpan.FromSeconds(6);

    /// <summary>Repite la orden aunque no cambie, por si el firmware la sobrescribió.</summary>
    public TimeSpan RefreshInterval { get; init; } = TimeSpan.FromSeconds(5);

    public int MaximumWriteFailures { get; init; } = 3;
}
