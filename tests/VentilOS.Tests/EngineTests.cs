using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Safety;
using VentilOS.Simulator;

namespace VentilOS.Tests;

public class EngineTests
{
    private const string Fan = "cpu.fan";

    private sealed class Bench
    {
        public readonly SimulatedClock Clock = new();
        public readonly SimulatedHardware Hardware;
        public readonly FanEngine Engine;
        public readonly List<EngineEvent> Events = [];
        public EngineState State = null!;

        public Bench(SimulatedMachine? machine = null, SafetyOptions? options = null)
        {
            Hardware = new SimulatedHardware(machine ?? SimulatedMachine.Desktop, Clock);
            Engine = new FanEngine(Hardware, Clock, options);
            Engine.EventRaised += Events.Add;
            State = Engine.Tick();
        }

        public Bench Run(int seconds)
        {
            for (var i = 0; i < seconds; i++)
            {
                Clock.Advance(TimeSpan.FromSeconds(1));
                State = Engine.Tick();
            }

            return this;
        }

        public FanStatus Status(string id = Fan) => State.Fans.Single(f => f.Fan.Id == id);
        public int Count(EngineEventCode code) => Events.Count(e => e.Code == code);

        public Bench WithFixed(double percent, string fan = Fan)
        {
            Assert.Equal(CommandResult.Accepted, Engine.EnableControl(fan));
            Assert.Equal(CommandResult.Accepted, Engine.Propose(fan, new FixedSetting(percent)));
            Assert.Equal(CommandResult.Accepted, Engine.Confirm(fan));
            return Run(1);
        }
    }

    private static CurveSetting CurveOn(params string[] sensors) => new(
        new FanCurve([new(30, 30), new(80, 90)]), new SensorMix(MixMode.Maximum, [.. sensors.Select(s => new MixInput(s))]));

    [Fact]
    public void Nothing_is_written_without_consent()
    {
        var bench = new Bench();
        Assert.Equal(CommandResult.ConsentRequired, bench.Engine.Propose(Fan, new FixedSetting(50)));
        bench.Engine.ApplyProfile(BuiltInProfiles.Create(bench.Hardware.Sensors, bench.Hardware.Fans).Single(p => p.Id == BuiltInProfiles.MaximumId));
        bench.Hardware.SetSensor("cpu.package", 99);
        bench.Run(30);
        Assert.Empty(bench.Hardware.Writes);
        Assert.Equal(FanControlState.ReadOnly, bench.Status().State);
    }

    [Fact]
    public void Locked_laptop_is_read_only_but_shows_temperatures_and_rpm()
    {
        var bench = new Bench(SimulatedMachine.LockedLaptop);
        Assert.Equal(CommandResult.ReadOnlyFan, bench.Engine.EnableControl(Fan));
        Assert.True(bench.Status().Rpm > 0);
        Assert.All(bench.State.Sensors, s => Assert.NotNull(s.Value));
        Assert.Contains(bench.State.Sensors, s => s.Sensor.Component == ComponentKind.Memory);
    }

    [Fact]
    public void Control_is_refused_if_it_cannot_be_given_back()
    {
        var machine = SimulatedMachine.Desktop with
        {
            Fans = [new(Fan, "Sin restauración", FanKind.Fan, true, CanRestore: false, true, 20)],
        };
        Assert.Equal(CommandResult.NoSafeRestore, new Bench(machine).Engine.EnableControl(Fan));
    }

    [Fact]
    public void Rpm_is_not_invented_when_only_percent_is_reported()
    {
        var bench = new Bench(SimulatedMachine.Laptop).WithFixed(60).Run(10);
        Assert.Null(bench.Status().Rpm);
        Assert.Equal(60, bench.Status().Percent);
        Assert.Equal(0, bench.Count(EngineEventCode.FanStalled));
    }

    [Fact]
    public void Minimum_and_maximum_respect_safe_limits()
    {
        Assert.Equal(20, new Bench().WithFixed(0).Hardware.PercentOf(Fan));
        Assert.Equal(100, new Bench().WithFixed(100).Hardware.PercentOf(Fan));
        Assert.Equal(SafetyOptions.MinimumPumpPercent, new Bench().WithFixed(0, "pump").Hardware.PercentOf("pump"));
    }

    [Fact]
    public void Unconfirmed_change_reverts_after_15_seconds()
    {
        var bench = new Bench().WithFixed(70);
        bench.Engine.Propose(Fan, new FixedSetting(30));
        bench.Run(5);
        bench.Engine.Propose(Fan, new FixedSetting(35));
        bench.Run(14);
        Assert.Equal(35, bench.Hardware.PercentOf(Fan));
        Assert.Equal(TimeSpan.FromSeconds(1), bench.Status().ConfirmationRemaining);
        bench.Run(1);
        Assert.Equal(70, bench.Hardware.PercentOf(Fan));
        Assert.Equal(1, bench.Count(EngineEventCode.ManualChangeReverted));
    }

    [Fact]
    public void Late_confirmation_does_not_keep_the_change()
    {
        var bench = new Bench().WithFixed(70);
        bench.Engine.Propose(Fan, new FixedSetting(30));
        bench.Clock.Advance(TimeSpan.FromSeconds(16));
        bench.Engine.Confirm(Fan);
        bench.Run(1);
        Assert.Equal(70, bench.Hardware.PercentOf(Fan));
    }

    [Fact]
    public void Curve_reacts_to_load_within_the_ramp()
    {
        var bench = new Bench();
        bench.Engine.EnableControl(Fan);
        bench.Engine.Propose(Fan, CurveOn("cpu.package"));
        bench.Engine.Confirm(Fan);
        bench.Run(30);
        var idle = bench.Hardware.PercentOf(Fan);
        bench.Hardware.Load = 100;
        for (var i = 0; i < 90; i++)
        {
            var before = bench.Hardware.PercentOf(Fan);
            bench.Run(1);
            Assert.InRange(bench.Hardware.PercentOf(Fan) - before, -4.001, 10.001);
        }

        Assert.True(bench.Hardware.PercentOf(Fan) > idle + 10);
    }

    [Fact]
    public void Slow_ramp_still_moves_with_short_ticks()
    {
        var bench = new Bench();
        bench.Engine.EnableControl(Fan);
        bench.Hardware.SetSensor("cpu.package", 80);
        bench.Engine.Propose(Fan, new CurveSetting(new FanCurve([new(30, 30), new(80, 90)]),
            new SensorMix(MixMode.Maximum, [new("cpu.package")]), rampUp: 2));
        bench.Engine.Confirm(Fan);
        bench.Engine.Tick();
        var start = bench.Hardware.PercentOf(Fan);
        for (var i = 0; i < 40; i++)
        {
            bench.Clock.Advance(TimeSpan.FromMilliseconds(100));
            bench.Engine.Tick();
        }

        Assert.Equal(start + 8, bench.Hardware.PercentOf(Fan), 3);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("impossible")]
    [InlineData("zero")]
    [InlineData("nan")]
    [InlineData("stopped")]
    public void Bad_sensor_returns_control_to_the_firmware_and_recovers(string fault)
    {
        var bench = new Bench();
        bench.Engine.EnableControl(Fan);
        bench.Engine.Propose(Fan, CurveOn("cpu.package", "gpu"));
        bench.Engine.Confirm(Fan);
        bench.Run(5);
        Assert.False(bench.Hardware.IsAutomatic(Fan));

        switch (fault)
        {
            case "missing": bench.Hardware.RemoveSensor("gpu"); break;
            case "impossible": bench.Hardware.SetSensor("gpu", 255); break;
            case "zero": bench.Hardware.SetSensor("gpu", 0); break;
            case "nan": bench.Hardware.SetSensor("gpu", double.NaN); break;
            case "stopped": bench.Hardware.StopSensor("gpu"); break;
        }

        bench.Run(7);
        Assert.True(bench.Hardware.IsAutomatic(Fan));
        Assert.Equal(FanControlState.SafeMode, bench.Status().State);

        bench.Hardware.RepairSensor("gpu");
        bench.Run(9);
        Assert.True(bench.Hardware.IsAutomatic(Fan));
        bench.Run(3);
        Assert.False(bench.Hardware.IsAutomatic(Fan));
        Assert.Equal(1, bench.Count(EngineEventCode.SafeModeEntered));
        Assert.Equal(1, bench.Count(EngineEventCode.SafeModeExited));
    }

    [Fact]
    public void Frozen_sensor_is_detected_only_when_load_changed()
    {
        var bench = new Bench();
        bench.Engine.EnableControl(Fan);
        bench.Engine.Propose(Fan, CurveOn("cpu.package"));
        bench.Engine.Confirm(Fan);
        bench.Run(2);
        bench.Hardware.FreezeSensor("cpu.package");
        bench.Run(120);
        Assert.False(bench.Hardware.IsAutomatic(Fan));
        bench.Hardware.Load = 90;
        bench.Run(2);
        Assert.True(bench.Hardware.IsAutomatic(Fan));
        Assert.Equal(SensorHealth.Frozen, bench.State.Sensors.Single(s => s.Sensor.Id == "cpu.package").Health);
    }

    [Fact]
    public void Fixed_speed_also_needs_a_processor_temperature()
    {
        var bench = new Bench().WithFixed(30);
        foreach (var id in new[] { "cpu.package", "cpu.core1", "cpu.core2" }) bench.Hardware.RemoveSensor(id);
        bench.Run(1);
        Assert.True(bench.Hardware.IsAutomatic(Fan));
    }

    [Fact]
    public void Critical_temperature_overrides_any_setting()
    {
        var bench = new Bench().WithFixed(20);
        bench.Hardware.SetSensor("cpu.package", 91);
        bench.Run(1);
        Assert.Equal(100, bench.Hardware.PercentOf(Fan));
        Assert.True(bench.State.IsCritical);
        bench.Hardware.SetSensor("cpu.package", 87);
        bench.Run(5);
        Assert.Equal(100, bench.Hardware.PercentOf(Fan));
        bench.Hardware.SetSensor("cpu.package", 84);
        bench.Run(1);
        Assert.Equal(20, bench.Hardware.PercentOf(Fan));
    }

    [Fact]
    public void Losing_sensors_while_critical_keeps_full_speed()
    {
        var bench = new Bench().WithFixed(20);
        bench.Hardware.SetSensor("cpu.package", 95);
        bench.Run(1);
        bench.Hardware.FailReads = true;
        bench.Run(30);
        Assert.Equal(100, bench.Hardware.PercentOf(Fan));
        Assert.False(bench.Hardware.IsAutomatic(Fan));
    }

    [Theory]
    [InlineData(20, 70)]
    [InlineData(150, 95)]
    [InlineData(double.NaN, 90)]
    public void Critical_limit_stays_in_a_safe_range(double requested, double expected) =>
        Assert.Equal(expected, new SafetyOptions { CriticalTemperature = requested }.CriticalTemperature);

    [Fact]
    public void Stopped_fan_raises_an_alert_and_is_pushed_to_full_speed()
    {
        var bench = new Bench().WithFixed(40);
        bench.Hardware.BlockFan(Fan);
        bench.Run(8);
        Assert.True(bench.Status().IsStalled);
        Assert.Equal(1, bench.Count(EngineEventCode.FanStalled));
        Assert.Equal(100, bench.Hardware.PercentOf(Fan));
        bench.Hardware.BlockFan(Fan, false);
        bench.Run(2);
        Assert.False(bench.Status().IsStalled);
        Assert.Equal(40, bench.Hardware.PercentOf(Fan));
    }

    [Fact]
    public void Repeated_write_failures_give_the_fan_back()
    {
        var bench = new Bench().WithFixed(40);
        bench.Hardware.FailWrites = true;
        bench.Engine.Propose(Fan, new FixedSetting(60));
        bench.Run(4);
        Assert.Equal(FanControlState.Faulted, bench.Status().State);
        Assert.True(bench.Hardware.IsAutomatic(Fan));
        Assert.Equal(3, bench.Count(EngineEventCode.WriteFailed));
    }

    [Fact]
    public void If_restoring_fails_the_fan_runs_at_full_speed_until_it_works()
    {
        var bench = new Bench().WithFixed(30);
        bench.Hardware.FailRestore = true;
        bench.Engine.Propose(Fan, AutomaticSetting.Instance);
        bench.Engine.Confirm(Fan);
        bench.Run(3);
        Assert.Equal(100, bench.Hardware.PercentOf(Fan));
        Assert.Equal(1, bench.Count(EngineEventCode.RestoreFailed));
        bench.Hardware.FailRestore = false;
        bench.Run(1);
        Assert.True(bench.Hardware.IsAutomatic(Fan));
    }

    [Fact]
    public void Suspend_returns_control_and_resume_waits_for_healthy_sensors()
    {
        var bench = new Bench().WithFixed(40);
        bench.Engine.Suspend();
        Assert.True(bench.Hardware.IsAutomatic(Fan));
        bench.Clock.Advance(TimeSpan.FromHours(2));
        bench.Engine.Resume();
        bench.Run(9);
        Assert.True(bench.Hardware.IsAutomatic(Fan));
        bench.Run(3);
        Assert.Equal(40, bench.Hardware.PercentOf(Fan));
    }

    [Fact]
    public void Closing_returns_every_fan()
    {
        var bench = new Bench().WithFixed(40).WithFixed(50, "case.fan");
        bench.Engine.Dispose();
        Assert.All(bench.Hardware.Fans, f => Assert.True(bench.Hardware.IsAutomatic(f.Id)));
        Assert.Throws<ObjectDisposedException>(() => bench.Engine.Tick());
    }

    [Fact]
    public void Watchdog_restores_when_the_service_stops_and_retries_if_it_fails()
    {
        var bench = new Bench().WithFixed(30);
        var watchdog = new HeartbeatWatchdog(bench.Clock, TimeSpan.FromSeconds(5), () => bench.Hardware.RestoreAutomatic(Fan));
        bench.Clock.Advance(TimeSpan.FromSeconds(4));
        watchdog.Beat();
        bench.Clock.Advance(TimeSpan.FromSeconds(4));
        Assert.False(watchdog.Check());

        bench.Hardware.FailRestore = true;
        bench.Clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Throws<IOException>(() => watchdog.Check());
        bench.Hardware.FailRestore = false;
        Assert.True(watchdog.Check());
        Assert.True(bench.Hardware.IsAutomatic(Fan));
        Assert.False(watchdog.Check());
    }

    [Fact]
    public void Faulty_event_listener_does_not_stop_the_protections()
    {
        var bench = new Bench().WithFixed(20);
        bench.Engine.EventRaised += _ => throw new InvalidOperationException();
        bench.Hardware.SetSensor("cpu.package", 95);
        bench.Run(1);
        Assert.Equal(100, bench.Hardware.PercentOf(Fan));
    }

    [Fact]
    public void Profile_with_unknown_sensor_changes_nothing()
    {
        var bench = new Bench().WithFixed(40);
        var profile = new FanProfile("x", "x", new Dictionary<string, FanSetting>
        {
            [Fan] = new FixedSetting(90), ["case.fan"] = CurveOn("otro"),
        });
        Assert.Equal(CommandResult.UnknownSensor, bench.Engine.ApplyProfile(profile));
        bench.Run(1);
        Assert.Equal(40, bench.Hardware.PercentOf(Fan));
    }

    [Fact]
    public void Built_in_profiles_work_and_silent_is_slower_than_gaming()
    {
        double SpeedWith(string id)
        {
            var bench = new Bench();
            foreach (var fan in bench.Hardware.Fans) bench.Engine.EnableControl(fan.Id);
            Assert.Equal(CommandResult.Accepted, bench.Engine.ApplyProfile(BuiltInProfiles.Create(bench.Hardware.Sensors, bench.Hardware.Fans).Single(p => p.Id == id)));
            bench.Hardware.Load = 40;
            bench.Run(300);
            Assert.False(bench.State.IsCritical);
            return bench.Hardware.PercentOf(Fan);
        }

        Assert.True(SpeedWith(BuiltInProfiles.SilentId) < SpeedWith(BuiltInProfiles.BalancedId));
        Assert.True(SpeedWith(BuiltInProfiles.BalancedId) < SpeedWith(BuiltInProfiles.GamingId));
        Assert.Equal(100, SpeedWith(BuiltInProfiles.MaximumId));
    }

    [Fact]
    public void Statistics_ignore_impossible_values()
    {
        var bench = new Bench();
        bench.Hardware.SetSensor("disk", 40);
        bench.Run(1);
        bench.Hardware.SetSensor("disk", 255);
        bench.Run(1);
        var disk = bench.State.Sensors.Single(s => s.Sensor.Id == "disk");
        Assert.Null(disk.Value);
        Assert.Equal(40, disk.Statistics!.Maximum);
    }
}
