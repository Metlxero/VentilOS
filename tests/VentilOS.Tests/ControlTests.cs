using VentilOS.Core.Control;

namespace VentilOS.Tests;

public class ControlTests
{
    private static readonly FanCurve Curve = new([new(40, 20), new(60, 40), new(80, 100)]);

    [Theory]
    [InlineData(10, 20)]
    [InlineData(40, 20)]
    [InlineData(50, 30)]
    [InlineData(60, 40)]
    [InlineData(70, 70)]
    [InlineData(80, 100)]
    [InlineData(120, 100)]
    public void Curve_interpolates_and_holds_its_ends(double temperature, double expected) =>
        Assert.Equal(expected, Curve.Evaluate(temperature), 6);

    [Fact]
    public void Curve_rejects_unsafe_shapes()
    {
        Assert.Throws<ArgumentException>(() => new FanCurve([new(40, 20)]));
        Assert.Throws<ArgumentException>(() => new FanCurve([new(40, 20), new(40, 30)]));
        Assert.Throws<ArgumentException>(() => new FanCurve([new(40, 50), new(60, 30)]));
        Assert.Throws<ArgumentException>(() => new FanCurve([new(40, 20), new(60, 101)]));
        Assert.Throws<ArgumentException>(() => new FanCurve([new(double.NaN, 20), new(60, 50)]));
        Assert.Throws<ArgumentException>(() => new FanCurve([.. Enumerable.Range(0, 17).Select(i => new CurvePoint(i, i))]));
    }

    [Theory]
    [InlineData(MixMode.Maximum, 80)]
    [InlineData(MixMode.Average, 60)]
    [InlineData(MixMode.Weighted, 50)]
    public void Mix_combines_sensors(MixMode mode, double expected)
    {
        var values = new Dictionary<string, double?> { ["a"] = 40, ["b"] = 80 };
        var mix = new SensorMix(mode, [new("a", 3), new("b", 1)]);
        Assert.Equal(expected, mix.Evaluate(values.GetValueOrDefault));
    }

    [Fact]
    public void Mix_gives_no_value_if_any_sensor_is_lost() =>
        Assert.Null(new SensorMix(MixMode.Maximum, [new("a"), new("b")]).Evaluate(id => id == "a" ? 40 : null));

    [Fact]
    public void Mix_rejects_empty_repeated_or_weightless_inputs()
    {
        Assert.Throws<ArgumentException>(() => new SensorMix(MixMode.Average, []));
        Assert.Throws<ArgumentException>(() => new SensorMix(MixMode.Average, [new("a"), new("a")]));
        Assert.Throws<ArgumentException>(() => new SensorMix(MixMode.Weighted, [new("a", 0)]));
    }

    [Fact]
    public void Hysteresis_follows_rises_and_ignores_small_drops()
    {
        var filter = new HysteresisFilter(3);
        Assert.Equal(50, filter.Apply(50));
        Assert.Equal(52, filter.Apply(52));
        Assert.Equal(52, filter.Apply(49));
        Assert.Equal(51, filter.Apply(48));
        Assert.Equal(55, filter.Apply(55));
    }

    [Fact]
    public void Ramp_limits_each_direction_separately()
    {
        var second = TimeSpan.FromSeconds(1);
        Assert.Equal(40, RampLimiter.Step(30, 90, second, 10, 4));
        Assert.Equal(86, RampLimiter.Step(90, 30, second, 10, 4));
        Assert.Equal(32, RampLimiter.Step(30, 32, second, 10, 4));
        Assert.Equal(30, RampLimiter.Step(30, 90, TimeSpan.FromSeconds(-5), 10, 4));
    }

    [Fact]
    public void Settings_reject_values_out_of_range()
    {
        var mix = new SensorMix(MixMode.Maximum, [new("a")]);
        Assert.Throws<ArgumentOutOfRangeException>(() => new FixedSetting(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FixedSetting(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveSetting(Curve, mix, hysteresis: 40));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveSetting(Curve, mix, rampUp: 0));
    }
}
