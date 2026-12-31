namespace VentilOS.Core.Hardware;

/// <summary>
/// Frontera con el hardware. Cada tipo de equipo tiene su propia implementación.
/// Solo admite porcentajes o modos por ventilador: nunca registros ni direcciones.
/// </summary>
public interface IHardwareProvider
{
    string Name { get; }

    IReadOnlyList<SensorDescriptor> Sensors { get; }

    IReadOnlyList<FanDescriptor> Fans { get; }

    HardwareSnapshot Read();

    void SetFanPercent(string fanId, double percent);

    /// <summary>Solo para los ventiladores con <see cref="FanDescriptor.HasModes"/>.</summary>
    void SetFanMode(string fanId, FanMode mode) => throw new NotSupportedException();

    /// <summary>Devuelve el ventilador al control del BIOS o firmware.</summary>
    void RestoreAutomatic(string fanId);
}
