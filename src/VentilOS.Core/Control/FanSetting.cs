using System.Text.Json.Serialization;

namespace VentilOS.Core.Control;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "mode")]
[JsonDerivedType(typeof(AutomaticSetting), "automatic")]
[JsonDerivedType(typeof(FixedSetting), "fixed")]
[JsonDerivedType(typeof(CurveSetting), "curve")]
public abstract record FanSetting;

/// <summary>El BIOS o firmware decide la velocidad.</summary>
public sealed record AutomaticSetting : FanSetting
{
    public static AutomaticSetting Instance { get; } = new();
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
