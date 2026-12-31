using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Machine;

namespace VentilOS.App.Services;

public enum HeatLevel { Unknown, Cool, Warm, Hot }

/// <summary>Convierte números en palabras. Los umbrales son una guía visual, no un límite de seguridad.</summary>
public static class Wording
{
    private const double Margin = 3;

    /// <param name="previous">Evita que el texto parpadee cuando la temperatura ronda un umbral.</param>
    public static HeatLevel Level(ComponentKind component, double? temperature, HeatLevel previous = HeatLevel.Unknown)
    {
        if (temperature is not { } t) return HeatLevel.Unknown;
        var (warm, hot) = component switch
        {
            ComponentKind.Storage => (50d, 60d),
            ComponentKind.Memory => (55d, 75d),
            _ => (68d, 82d),
        };
        if (previous == HeatLevel.Hot) hot -= Margin;
        if (previous is HeatLevel.Hot or HeatLevel.Warm) warm -= Margin;
        return t >= hot ? HeatLevel.Hot : t >= warm ? HeatLevel.Warm : HeatLevel.Cool;
    }

    public static string Name(HeatLevel level) => Texts.Get(level switch
    {
        HeatLevel.Cool => "level.cool",
        HeatLevel.Warm => "level.warm",
        HeatLevel.Hot => "level.hot",
        _ => "level.none",
    });

    public static string FanPace(double? percent, double? rpm) => Texts.Get((percent, rpm) switch
    {
        (_, 0) => "fan.stopped",
        (null, > 0) => "fan.turning",
        (null, _) => "fan.nodata",
        ( <= 0, _) => "fan.stopped",
        ( < 45, _) => "fan.slow",
        ( < 70, _) => "fan.medium",
        ( < 97, _) => "fan.fast",
        _ => "fan.full",
    });

    public static string Support(SupportReason reason) => Texts.Get(reason switch
    {
        SupportReason.DesktopController => "support.desktop",
        SupportReason.VendorMethod or SupportReason.ExactProfile => "support.laptop",
        SupportReason.VendorMethodUntested => "support.modes.untested",
        SupportReason.ModelNotInCatalog => "support.notincatalog",
        SupportReason.ModelUnknown => "support.unknown",
        SupportReason.ProfileNotConfirmed => "support.notconfirmed",
        SupportReason.DriverMissing => "support.driver",
        SupportReason.NoDesktopController => "support.nocontroller",
        _ => "support.unsafe",
    });

    public static string Refusal(CommandResult result) => Texts.Get(result switch
    {
        CommandResult.TooHot => "refusal.hot",
        CommandResult.TestRequired => "refusal.test",
        CommandResult.UnknownSensor => "refusal.sensor",
        _ => "refusal.other",
    });

    public static string MachineName(MachineIdentity machine)
    {
        if (string.IsNullOrWhiteSpace(machine.Manufacturer)) return Texts.Get("machine.unknown");
        return machine.Model.StartsWith(machine.Manufacturer, StringComparison.OrdinalIgnoreCase)
            ? machine.Model
            : $"{machine.Manufacturer} {machine.Model}";
    }

    public static string Temperature(double? value) => value is { } v ? $"{Math.Round(v).ToString("0", Texts.Culture)} °C" : "–";

    public static string Number(double value) => Math.Round(value).ToString("N0", Texts.Culture);
}
