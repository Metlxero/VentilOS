using VentilOS.Core.Hardware;

namespace VentilOS.Core.Control;

/// <summary>Conjunto de ajustes por ventilador. Los que no aparecen quedan en automático.</summary>
public sealed record FanProfile(string Id, string Name, IReadOnlyDictionary<string, FanSetting> Fans);

public static class BuiltInProfiles
{
    public const string AutomaticId = "automatic";
    public const string CustomId = "custom";
    public const string SilentId = "silent";
    public const string BalancedId = "balanced";
    public const string GamingId = "gaming";
    public const string MaximumId = "maximum";

    /// <summary>Todos los ventiladores en manos del BIOS o firmware.</summary>
    public static FanProfile Automatic { get; } = new(AutomaticId, AutomaticId, new Dictionary<string, FanSetting>());

    private static readonly FanCurve Silent = new([new(40, 25), new(60, 35), new(75, 60), new(85, 100)]);
    private static readonly FanCurve Balanced = new([new(40, 30), new(55, 45), new(70, 70), new(82, 100)]);
    private static readonly FanCurve Gaming = new([new(40, 45), new(55, 60), new(68, 85), new(78, 100)]);

    /// <summary>Crea los perfiles para los ventiladores y sensores reales del equipo. Con modos del fabricante solo hay dos.</summary>
    public static IReadOnlyList<FanProfile> Create(IReadOnlyList<SensorDescriptor> sensors, IReadOnlyList<FanDescriptor> fans)
    {
        var inputs = sensors
            .Where(s => s is { Kind: SensorKind.Temperature, IsPrimary: true, Component: ComponentKind.Cpu or ComponentKind.Gpu })
            .Select(s => new MixInput(s.Id)).ToArray();

        var controllable = fans.Where(f => f.IsControllable).ToArray();
        if (controllable.Length > 0 && controllable.All(f => f.HasModes))
        {
            FanProfile Mode(string id, string name, FanMode mode) => new(id, name, controllable.ToDictionary(f => f.Id, _ => ModeSetting.For(mode)));
            return [Mode(SilentId, "Silencio", FanMode.Quiet), Mode(GamingId, "Juego", FanMode.Performance)];
        }

        // Un ventilador con modos junto a otros con porcentaje se queda en automático.
        var percent = controllable.Where(f => !f.HasModes).ToArray();
        FanProfile Build(string id, string name, FanCurve curve) => new(id, name, percent
            .ToDictionary(f => f.Id, f => inputs.Length == 0
                ? AutomaticSetting.Instance
                : (FanSetting)new CurveSetting(curve, new SensorMix(MixMode.Maximum, inputs))));

        return
        [
            Build(SilentId, "Silencio", Silent),
            Build(BalancedId, "Equilibrado", Balanced),
            Build(GamingId, "Juego", Gaming),
            new(MaximumId, "Máximo", percent.ToDictionary(f => f.Id, f => (FanSetting)new FixedSetting(100))),
        ];
    }
}
