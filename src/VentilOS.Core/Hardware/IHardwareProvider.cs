namespace VentilOS.Core.Hardware;

/// <summary>
/// Frontera con el hardware. Cada tipo de equipo tiene su propia implementación.
/// Solo admite porcentajes por ventilador: nunca registros ni direcciones.
/// </summary>
public interface IHardwareProvider
{
    string Name { get; }

    IReadOnlyList<SensorDescriptor> Sensors { get; }

    IReadOnlyList<FanDescriptor> Fans { get; }

    HardwareSnapshot Read();

    void SetFanPercent(string fanId, double percent);

    /// <summary>Devuelve el ventilador al control del BIOS o firmware.</summary>
    void RestoreAutomatic(string fanId);
}
