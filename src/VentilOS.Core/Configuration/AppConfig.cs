using VentilOS.Core.Control;
using VentilOS.Core.Machine;

namespace VentilOS.Core.Configuration;

public sealed record AppConfig
{
    public const int CurrentSchema = 1;

    public int SchemaVersion { get; init; } = CurrentSchema;

    /// <summary>Equipo donde se dieron los permisos de control.</summary>
    public string? MachineFingerprint { get; init; }

    /// <summary>Modo elegido por el usuario. Null usa el detectado.</summary>
    public FormFactor? ModeOverride { get; init; }

    public double CriticalTemperature { get; init; } = 90;

    public string ActiveProfileId { get; init; } = BuiltInProfiles.BalancedId;

    public IReadOnlyList<FanProfile> CustomProfiles { get; init; } = [];

    public IReadOnlyDictionary<string, string> FanNames { get; init; } = new Dictionary<string, string>();

    /// <summary>Ventiladores que el usuario autorizó a controlar.</summary>
    public IReadOnlyList<string> ControlledFans { get; init; } = [];

    /// <summary>
    /// Adapta la configuración al equipo actual. Si viene de otro, se retiran los permisos
    /// y hay que volver a darlos: los ventiladores no son los mismos.
    /// </summary>
    public AppConfig ForMachine(MachineIdentity machine) => MachineFingerprint == machine.Fingerprint
        ? this
        : this with { MachineFingerprint = machine.Fingerprint, ControlledFans = [], ModeOverride = null };
}
