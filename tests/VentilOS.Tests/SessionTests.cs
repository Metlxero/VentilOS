using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Simulator;

namespace VentilOS.Tests;

public class SessionTests
{
    private readonly SimulatedClock _clock = new();
    private readonly List<ControlPlan> _saved = [];

    private (ControlSession Session, SimulatedHardware Hardware) Start(SimulatedMachine machine, ControlPlan? plan = null, bool canControl = true)
    {
        var hardware = new SimulatedHardware(machine, _clock);
        return (new ControlSession(hardware, _clock, canControl, plan ?? new ControlPlan(), _saved.Add), hardware);
    }

    private void Run(ControlSession session, int seconds, Func<bool>? until = null)
    {
        for (var i = 0; i < seconds && until?.Invoke() != true; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            session.Tick();
        }
    }

    private static ControlPlan Plan(double percent, params string[] fans) => new()
    {
        ControlledFans = fans, Profile = new("p", "P", fans.ToDictionary(f => f, FanSetting (_) => new FixedSetting(percent))),
    };

    [Fact]
    public void Saved_plan_is_applied_without_any_app()
    {
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(60, "cpu.fan"));
        Run(session, 3);
        Assert.Equal(60, hardware.PercentOf("cpu.fan"));
        session.Dispose();
        Assert.True(hardware.IsAutomatic("cpu.fan"));
    }

    [Fact]
    public void Read_only_machine_ignores_the_plan()
    {
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(60, "cpu.fan"), canControl: false);
        Run(session, 3);
        Assert.Equal(CommandResult.ConsentRequired, session.Execute(new TrySetting("cpu.fan", new FixedSetting(50))));
        Assert.Empty(hardware.Writes);
    }

    [Fact]
    public void Untested_laptop_fan_can_only_go_up_first()
    {
        var (session, hardware) = Start(SimulatedMachine.Laptop, Plan(40, "cpu.fan"));
        Run(session, 3);
        Assert.Empty(hardware.Writes);
        Assert.Equal(CommandResult.TestRequired, session.Execute(new TrySetting("cpu.fan", new FixedSetting(40))));

        Assert.Equal(CommandResult.Accepted, session.Execute(new StartRun("cpu.fan", FanRunKind.Identify)));
        Run(session, 4);
        Assert.Equal(100, hardware.PercentOf("cpu.fan"));
        Run(session, 8);
        Assert.True(hardware.IsAutomatic("cpu.fan"));

        session.Execute(new SetPlan(session.Plan with { Setups = new Dictionary<string, FanSetup> { ["cpu.fan"] = new(IsTested: true) } }));
        Run(session, 3);
        Assert.Equal(40, hardware.PercentOf("cpu.fan"));
    }

    [Fact]
    public void Measuring_finds_the_real_minimum_and_it_is_remembered()
    {
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(60, "cpu.fan"));
        hardware.Load = 5;
        Run(session, 60);
        Assert.Equal(CommandResult.Accepted, session.Execute(new StartRun("cpu.fan", FanRunKind.Calibrate)));
        Run(session, 200, () => session.Plan.Setups.ContainsKey("cpu.fan"));
        var measured = session.Plan.Setups["cpu.fan"].Measurement!;
        Assert.True(measured.MaximumRpm > 0);
        Assert.InRange(measured.StartPercent, 1, 60);
        Assert.Equal(Math.Clamp(measured.StartPercent + 5, 10, 100), session.Fans.Single(f => f.Id == "cpu.fan").MinimumSafePercent);
        Assert.Contains("cpu.fan", _saved[^1].Setups.Keys);
        Run(session, 3);
        Assert.Equal(60, hardware.PercentOf("cpu.fan"));
    }

    [Fact]
    public void Heat_interrupts_a_test()
    {
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(60, "cpu.fan"));
        Run(session, 2);
        session.Execute(new StartRun("cpu.fan", FanRunKind.Calibrate));
        Run(session, 20);
        hardware.SetSensor("cpu.package", 80);
        Run(session, 2);
        Assert.Contains(session.State().Events, e => e.Code == EngineEventCode.RunAborted);
        Assert.Equal(CommandResult.TooHot, session.Execute(new StartRun("cpu.fan", FanRunKind.Identify)));
    }

    [Fact]
    public void Marking_a_pump_keeps_it_fast_and_forbids_measuring()
    {
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(30, "cpu.fan"));
        session.Execute(new SetPlan(session.Plan with { Setups = new Dictionary<string, FanSetup> { ["cpu.fan"] = new(IsPump: true) } }));
        Run(session, 3);
        Assert.Equal(50, hardware.PercentOf("cpu.fan"));
        Assert.Equal(CommandResult.NotSupported, session.Execute(new StartRun("cpu.fan", FanRunKind.Calibrate)));
    }

    /// <summary>Algunas laptops se duermen sin avisar al servicio.</summary>
    [Fact]
    public void Waking_up_without_notice_waits_for_the_sensors()
    {
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(60, "cpu.fan"));
        Run(session, 3);
        _clock.Advance(TimeSpan.FromHours(2));
        session.Tick();
        Assert.True(hardware.IsAutomatic("cpu.fan"));
        Run(session, 15);
        Assert.Equal(60, hardware.PercentOf("cpu.fan"));
    }

    [Fact]
    public void Profile_for_missing_sensors_is_refused_but_removed_permissions_stay_removed()
    {
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(60, "cpu.fan", "case.fan"));
        Run(session, 3);
        var bad = new FanProfile("b", "B", new Dictionary<string, FanSetting> { ["case.fan"] = new QuietSetting(70, new(MixMode.Maximum, [new("no.existe")])) });
        Assert.Equal(CommandResult.UnknownSensor, session.Execute(new SetPlan(session.Plan with { ControlledFans = ["case.fan"], Profile = bad })));
        Run(session, 3);
        Assert.True(hardware.IsAutomatic("cpu.fan"));
        Assert.Equal("p", session.Plan.Profile.Id);
    }

    [Fact]
    public void Quiet_mode_settles_near_the_limit_without_passing_it()
    {
        var quiet = new QuietSetting(70, new(MixMode.Maximum, [new("cpu.package")]));
        var (session, hardware) = Start(SimulatedMachine.Desktop, Plan(60, "cpu.fan"));
        hardware.Load = 60;
        Run(session, 5);
        session.Execute(new TrySetting("cpu.fan", quiet));
        session.Execute(new KeepSetting("cpu.fan"));
        var hottest = 0.0;
        for (var i = 0; i < 900; i++)
        {
            Run(session, 1);
            if (i > 300) hottest = Math.Max(hottest, session.State().Engine.Sensors.Single(s => s.Sensor.Id == "cpu.package").Value ?? 0);
        }

        Assert.InRange(hottest, 40, 71);
        Assert.Equal(BuiltInProfiles.CustomId, session.Plan.Profile.Id);
    }
}
