using VentilOS.Core.Automation;
using VentilOS.Core.Control;
using VentilOS.Core.Machine;
using VentilOS.Core.Monitoring;

namespace VentilOS.Core.Configuration;

public enum ThemePreference { System, Light, Dark }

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

    /// <summary>El usuario ya respondió la bienvenida en este equipo.</summary>
    public bool SetupCompleted { get; init; }

    public ThemePreference Theme { get; init; } = ThemePreference.System;

    /// <summary>"es" o "en". Null equivale a español.</summary>
    public string? Language { get; init; }

    /// <summary>Mantiene quieto el dibujo del ventilador.</summary>
    public bool ReduceMotion { get; init; }

    /// <summary>Al cerrar la ventana, el programa sigue en la bandeja.</summary>
    public bool KeepInTray { get; init; } = true;

    /// <summary>Consultar en GitHub si hay una versión nueva.</summary>
    public bool CheckUpdates { get; init; } = true;

    /// <summary>Temperatura del procesador a la que se avisa. Null no avisa.</summary>
    public double? AlertTemperature { get; init; } = 85;

    /// <summary>Muestra la temperatura sobre los demás programas.</summary>
    public bool ShowOverlay { get; init; }

    /// <summary>Atajos de teclado que funcionan desde cualquier programa.</summary>
    public bool UseHotkeys { get; init; }

    public IReadOnlyList<ProfileRule> Rules { get; init; } = [];

    /// <summary>Complementos permitidos, con la huella que tenían al permitirlos.</summary>
    public IReadOnlyDictionary<string, string> EnabledPlugins { get; init; } = new Dictionary<string, string>();

    /// <summary>Últimas pruebas térmicas, de la más antigua a la más nueva.</summary>
    public IReadOnlyList<ThermalResult> ThermalResults { get; init; } = [];

    /// <summary>Ventiladores que el usuario autorizó a controlar.</summary>
    public IReadOnlyList<string> ControlledFans { get; init; } = [];

    /// <summary>
    /// Adapta la configuración al equipo actual. Si viene de otro, se retiran los permisos
    /// y hay que volver a darlos: los ventiladores no son los mismos.
    /// </summary>
    public AppConfig ForMachine(MachineIdentity machine) => MachineFingerprint == machine.Fingerprint
        ? this
        : this with { MachineFingerprint = machine.Fingerprint, ControlledFans = [], ModeOverride = null, SetupCompleted = false, ThermalResults = [] };
}
