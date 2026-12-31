using System.Text.Json.Serialization;
using VentilOS.Core.Hardware;

namespace VentilOS.Core.Control;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "mode")]
[JsonDerivedType(typeof(AutomaticSetting), "automatic")]
[JsonDerivedType(typeof(FixedSetting), "fixed")]
[JsonDerivedType(typeof(CurveSetting), "curve")]
[JsonDerivedType(typeof(QuietSetting), "quiet")]
[JsonDerivedType(typeof(ModeSetting), "vendor")]
public abstract record FanSetting;

/// <summary>El BIOS o firmware decide la velocidad.</summary>
public sealed record AutomaticSetting : FanSetting
{
    public static AutomaticSetting Instance { get; } = new();
}

/// <summary>Un modo del fabricante. Para el automático se usa <see cref="AutomaticSetting"/>.</summary>
public sealed record ModeSetting : FanSetting
{
    [JsonConstructor]
    public ModeSetting(FanMode choice)
    {
        if (choice is not (FanMode.Quiet or FanMode.Performance)) throw new ArgumentOutOfRangeException(nameof(choice));
        Choice = choice;
    }

    public FanMode Choice { get; }

    public static FanSetting For(FanMode mode) => mode == FanMode.Automatic ? AutomaticSetting.Instance : new ModeSetting(mode);
}

public sealed record FixedSetting : FanSetting
{
    [JsonConstructor]
    public FixedSetting(double percent)
    {
        if (!(percent is >= 0 and <= 100))
            throw new ArgumentOutOfRangeException(nameof(percent), "La velocidad debe estar entre 0 y 100.");
        Percent = percent;
    }

    public double Percent { get; }
}

public sealed record CurveSetting : FanSetting
{
    [JsonConstructor]
    public CurveSetting(FanCurve curve, SensorMix source, double hysteresis = 3, double rampUp = 10, double rampDown = 4)
    {
        ArgumentNullException.ThrowIfNull(curve);
        ArgumentNullException.ThrowIfNull(source);
        if (!(hysteresis is >= 0 and <= 15)) throw new ArgumentOutOfRangeException(nameof(hysteresis));
        // La subida tiene un mínimo para que el ventilador siempre alcance a reaccionar.
        if (!(rampUp is >= 2 and <= 100)) throw new ArgumentOutOfRangeException(nameof(rampUp));
        if (!(rampDown is >= 0.5 and <= 100)) throw new ArgumentOutOfRangeException(nameof(rampDown));
        (Curve, Source, Hysteresis, RampUp, RampDown) = (curve, source, hysteresis, rampUp, rampDown);
    }

    public FanCurve Curve { get; }
    public SensorMix Source { get; }
    public double Hysteresis { get; }
    public double RampUp { get; }
    public double RampDown { get; }
}

/// <summary>Lo más silencioso posible sin pasar de una temperatura.</summary>
public sealed record QuietSetting : FanSetting
{
    public const double LowestLimit = 50;
    public const double HighestLimit = 85;

    // Se empieza a subir un poco antes del límite para no llegar a tocarlo.
    private const double Anticipation = 2;
    private const double PercentPerDegree = 0.6;
    private const double FastestUp = 10;
    private const double FastestDown = 0.5;

    [JsonConstructor]
    public QuietSetting(double limit, SensorMix source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!(limit is >= LowestLimit and <= HighestLimit)) throw new ArgumentOutOfRangeException(nameof(limit));
        (Limit, Source) = (limit, source);
    }

    public double Limit { get; }
    public SensorMix Source { get; }

    /// <summary>Sube rápido y baja despacio, para que el ruido no vaya y venga.</summary>
    public double Next(double current, double temperature, TimeSpan elapsed)
    {
        var rate = Math.Clamp((temperature - (Limit - Anticipation)) * PercentPerDegree, -FastestDown, FastestUp);
        return Math.Clamp(current + rate * Math.Max(0, elapsed.TotalSeconds), 0, 100);
    }
}
