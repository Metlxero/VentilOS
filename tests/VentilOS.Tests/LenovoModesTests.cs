using System.Buffers.Binary;
using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Laptops;
using VentilOS.Core.Machine;
using VentilOS.Core.Safety;
using VentilOS.Simulator;

namespace VentilOS.Tests;

public class LenovoModesTests
{
    private const string Fan = LenovoModes.FanId;

    /// <summary>Contesta lo mismo que la Yoga 7 14ITL5 real en la prueba del 31 de diciembre de 2026.</summary>
    private sealed class Yoga : ILenovoPower
    {
        public uint Version = 0x40000101, Functions = 0x08790001, Current = 0x0001FB01;
        public bool Ignores, Refuses, Gone;
        public readonly List<uint> Orders = [];

        public uint Ask(uint order)
        {
            if (Gone) throw new IOException();
            switch (order)
            {
                case 0: return Version;
                case 2: return Current;
                case 3: return Functions;
            }

            Orders.Add(order);
            if (Refuses) return 0xA;
            var answer = order switch { 0x0012B001 => 0x08012B01u, 0x0013B001 => 0x08013B01u, 0x000FB001 => 0x0001FB01u, _ => throw new InvalidOperationException($"Orden no permitida: {order:X8}") };
            if (!Ignores) Current = answer;
            return answer;
        }
    }

    private static MachineIdentity Laptop(string model, string vendor = "LENOVO", FormFactor kind = FormFactor.Laptop) => new(vendor, model, "LNVNB161216", "F5CN64WW", kind);

    private static AcpiTable Firmware(params byte[] body)
    {
        var data = new byte[36 + body.Length];
        "DSDT"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)data.Length);
        "CB-01   "u8.CopyTo(data.AsSpan(16));
        body.CopyTo(data, 36);
        return AcpiTable.Read(data)!;
    }

    // Así empieza la función en el firmware de la Yoga, y así se ve una llamada a ella.
    private static readonly AcpiTable WithModes = Firmware([0x14, 0x4A, 0x83, .. "DYTC"u8, 0x09]);
    private static readonly AcpiTable OnlyCalled = Firmware([.. "PC0_DYTC"u8, 0x0C]);

    [Fact]
    public void Only_a_lenovo_laptop_whose_firmware_has_the_function_is_asked()
    {
        Assert.True(LenovoModes.MayHave(Laptop("Yoga 7 14ITL5"), WithModes));
        Assert.True(LenovoModes.MayHave(Laptop("Yoga 7 15ITL5"), WithModes));
        Assert.False(LenovoModes.MayHave(Laptop("Yoga 7 14ITL5"), OnlyCalled));
        Assert.False(LenovoModes.MayHave(Laptop("Yoga 7 14ITL5"), null));
        Assert.False(LenovoModes.MayHave(Laptop("Yoga 7 14ITL5", "HP"), WithModes));
        Assert.False(LenovoModes.MayHave(Laptop("IdeaCentre", kind: FormFactor.Desktop), WithModes));
    }

    [Theory]
    [InlineData("Yoga 7 14ITL5", true)]
    [InlineData("yoga 7  14itl5", true)]
    [InlineData("Yoga 7 15ITL5", false)]
    [InlineData("Yoga 7 14ITL5 Pro", false)]
    [InlineData("Yoga 7", false)]
    public void Only_the_exact_model_counts_as_tested(string model, bool tested) =>
        Assert.Equal(tested, LenovoModes.IsTestedModel(Laptop(model)));

    [Fact]
    public void Recognizing_only_asks()
    {
        var yoga = new Yoga();
        var modes = new LenovoModes(yoga, tested: true);
        Assert.True(modes.LooksRight());
        Assert.Equal(FanMode.Automatic, modes.Mode);
        Assert.Contains("0x08790001", modes.Facts);
        Assert.Empty(yoga.Orders);
    }

    [Theory]
    [InlineData(0x40000100u, 0x08790001u, 0x0001FB01u)] // No contesta como válida.
    [InlineData(0x40000001u, 0x08790001u, 0x0001FB01u)] // Función apagada.
    [InlineData(0x30000101u, 0x08790001u, 0x0001FB01u)] // Revisión que ni Linux admite.
    [InlineData(0x40000101u, 0x00790001u, 0x0001FB01u)] // No admite los modos.
    [InlineData(0x40000101u, 0x08790001u, 0x00000001u)] // Está en otra función.
    [InlineData(0x40000101u, 0x08790001u, 0x00015B01u)] // Un modo que no se conoce.
    public void Unexpected_answers_offer_nothing(uint version, uint functions, uint mode)
    {
        var yoga = new Yoga { Version = version, Functions = functions, Current = mode };
        Assert.False(new LenovoModes(yoga, tested: true).LooksRight());
        Assert.Empty(yoga.Orders);
    }

    [Fact]
    public void Each_mode_is_sent_checked_and_undone()
    {
        var yoga = new Yoga();
        var modes = new LenovoModes(yoga, tested: true);
        modes.SetMode(Fan, FanMode.Performance);
        Assert.Equal(FanMode.Performance, modes.Mode);
        modes.SetMode(Fan, FanMode.Quiet);
        Assert.Equal(FanMode.Quiet, modes.Mode);
        modes.Restore(Fan);
        Assert.Equal(FanMode.Automatic, modes.Mode);
        Assert.Equal([0x0012B001u, 0x0013B001u, 0x000FB001u], yoga.Orders);
        Assert.Throws<IOException>(() => modes.Set(Fan, 100));
    }

    [Fact]
    public void Saying_yes_without_doing_it_is_a_failure()
    {
        Assert.Throws<IOException>(() => new LenovoModes(new Yoga { Ignores = true }, true).SetMode(Fan, FanMode.Quiet));
        Assert.Throws<IOException>(() => new LenovoModes(new Yoga { Refuses = true }, true).SetMode(Fan, FanMode.Quiet));
    }

    [Fact]
    public void Old_mode_is_not_shown_when_the_laptop_stops_answering()
    {
        var yoga = new Yoga();
        var modes = new LenovoModes(yoga, tested: true);
        modes.LooksRight();
        yoga.Gone = true;
        Assert.Throws<IOException>(() => modes.Poll(DateTimeOffset.UnixEpoch.AddDays(1)));
        Assert.Null(modes.Mode);
    }

    [Fact]
    public void After_a_crash_the_mode_goes_back_to_automatic()
    {
        var log = new Log();
        var yoga = new Yoga();
        new GuardedFans(_ => new LenovoModes(yoga, true), log).SetMode(Fan, FanMode.Quiet);
        Assert.Contains(Fan, log.Fans);
        var next = new GuardedFans(_ => new LenovoModes(yoga, true), log);
        next.Recover();
        Assert.False(next.NeedsRestart);
        Assert.Empty(log.Fans);
        Assert.Equal(0x000FB001u, yoga.Orders[^1]);
    }

    private sealed class Log : IOwnershipLog
    {
        public readonly HashSet<string> Fans = [];
        public IReadOnlyCollection<string> Read() => [.. Fans];
        public void Add(string fanId) => Fans.Add(fanId);
        public void Remove(string fanId) => Fans.Remove(fanId);
    }

    private readonly SimulatedClock _clock = new();
    private readonly List<ControlPlan> _saved = [];

    private (ControlSession, SimulatedHardware) Start(SimulatedMachine machine, FanSetting? setting = null, bool allowed = true)
    {
        var hardware = new SimulatedHardware(machine, _clock);
        var plan = new ControlPlan { ControlledFans = allowed ? [Fan] : [] };
        if (setting is not null) plan = plan with { Profile = Profile(hardware, setting) };
        var session = new ControlSession(hardware, _clock, true, plan, _saved.Add);
        Run(session, 2);
        return (session, hardware);
    }

    private static FanProfile Profile(SimulatedHardware hardware, FanSetting setting) =>
        BuiltInProfiles.Create(hardware.Sensors, hardware.Fans).Single(p => p.Fans[Fan] == setting);

    private void Run(ControlSession session, int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            session.Tick();
        }
    }

    private static readonly FanSetting Quiet = new ModeSetting(FanMode.Quiet), Strong = new ModeSetting(FanMode.Performance);

    [Fact]
    public void Saved_mode_is_applied_once_and_undone_at_the_end()
    {
        var (session, hardware) = Start(SimulatedMachine.ModesLaptop, Quiet);
        Run(session, 30);
        Assert.Equal([FanMode.Quiet], hardware.ModeWrites);
        Assert.Equal(FanMode.Quiet, session.State().Engine.Fans[0].Mode);
        session.Suspend();
        Assert.Equal(FanMode.Automatic, hardware.ModeOf(Fan));
        session.Resume();
        Run(session, 2);
        Assert.Equal(FanMode.Quiet, hardware.ModeOf(Fan));
        session.Dispose();
        Assert.Equal(FanMode.Automatic, hardware.ModeOf(Fan));
    }

    [Fact]
    public void Nothing_is_sent_without_permission()
    {
        var (session, hardware) = Start(SimulatedMachine.ModesLaptop, Quiet, allowed: false);
        Assert.Equal(CommandResult.ConsentRequired, session.Execute(new TrySetting(Fan, Quiet)));
        hardware.PressModeKey(Fan, FanMode.Performance);
        Run(session, 5);
        session.Dispose();
        Assert.Empty(hardware.ModeWrites);
        Assert.Equal(FanMode.Performance, hardware.ModeOf(Fan));
    }

    [Fact]
    public void Giving_permission_keeps_the_mode_the_laptop_already_had()
    {
        var hardware = new SimulatedHardware(SimulatedMachine.UntestedModesLaptop, _clock);
        hardware.PressModeKey(Fan, FanMode.Quiet);
        var session = new ControlSession(hardware, _clock, true, new ControlPlan { ControlledFans = [Fan] });
        Run(session, 5);
        Assert.Empty(hardware.ModeWrites);
        Assert.Equal(FanMode.Quiet, hardware.ModeOf(Fan));

        // Pero si se pide automático, se pone.
        session.Execute(new TrySetting(Fan, AutomaticSetting.Instance));
        Run(session, 2);
        Assert.Equal(FanMode.Automatic, hardware.ModeOf(Fan));
    }

    [Fact]
    public void Percentages_and_modes_do_not_mix()
    {
        var (session, hardware) = Start(SimulatedMachine.ModesLaptop);
        Assert.Equal(CommandResult.NotSupported, session.Execute(new TrySetting(Fan, new FixedSetting(100))));
        Assert.Equal(CommandResult.NotSupported, session.Execute(new StartRun(Fan, FanRunKind.Identify)));
        Assert.Empty(hardware.Writes);
        using var desktop = new ControlSession(new SimulatedHardware(SimulatedMachine.Desktop, _clock), _clock, true, new ControlPlan { ControlledFans = ["cpu.fan"] });
        Assert.Equal(CommandResult.NotSupported, desktop.Execute(new TrySetting("cpu.fan", Quiet)));
    }

    [Fact]
    public void Keyboard_choice_is_respected_and_remembered()
    {
        var (session, hardware) = Start(SimulatedMachine.ModesLaptop, Quiet);
        hardware.PressModeKey(Fan, FanMode.Performance);
        Run(session, 5);
        Assert.Equal([FanMode.Quiet], hardware.ModeWrites);
        Assert.Equal(BuiltInProfiles.GamingId, session.Plan.Profile.Id);
        Assert.Equal(BuiltInProfiles.GamingId, _saved[^1].Profile.Id);
        hardware.PressModeKey(Fan, FanMode.Automatic);
        Run(session, 2);
        Assert.Equal(BuiltInProfiles.AutomaticId, session.Plan.Profile.Id);
    }

    [Fact]
    public void Quiet_pauses_when_too_hot_but_strong_does_not()
    {
        var (session, hardware) = Start(SimulatedMachine.ModesLaptop, Quiet);
        hardware.SetSensor("cpu.package", 96);
        Run(session, 3);
        Assert.Equal(FanMode.Automatic, hardware.ModeOf(Fan));
        Assert.Equal(BuiltInProfiles.SilentId, session.Plan.Profile.Id);
        session.Execute(new SetPlan(session.Plan with { Profile = Profile(hardware, Strong) }));
        Run(session, 3);
        Assert.Equal(FanMode.Performance, hardware.ModeOf(Fan));
        session.Execute(new SetPlan(session.Plan with { Profile = Profile(hardware, Quiet) }));
        hardware.SetSensor("cpu.package", 60);
        Run(session, 3);
        Assert.Equal(FanMode.Quiet, hardware.ModeOf(Fan));
    }

    [Fact]
    public void Untested_model_undoes_the_change_unless_it_is_kept()
    {
        var (session, hardware) = Start(SimulatedMachine.UntestedModesLaptop, Quiet);
        // Un plan guardado o enviado no se salta la prueba.
        Assert.Equal(FanMode.Automatic, hardware.ModeOf(Fan));
        Assert.Equal(CommandResult.Accepted, session.Execute(new TrySetting(Fan, Quiet)));
        Assert.Equal(FanMode.Quiet, hardware.ModeOf(Fan));
        Run(session, 16);
        Assert.Equal(FanMode.Automatic, hardware.ModeOf(Fan));

        // Conservar tarde no revive nada.
        session.Execute(new KeepSetting(Fan));
        Assert.False(session.Plan.Setups.GetValueOrDefault(Fan) is { IsTested: true });

        session.Execute(new TrySetting(Fan, Quiet));
        Run(session, 3);
        session.Execute(new KeepSetting(Fan));
        Run(session, 30);
        Assert.Equal(FanMode.Quiet, hardware.ModeOf(Fan));
        Assert.True(_saved[^1].Setups[Fan].IsTested);
        Assert.Equal(BuiltInProfiles.SilentId, _saved[^1].Profile.Id);
    }

    [Fact]
    public void Laptop_that_refuses_is_left_alone()
    {
        var (session, hardware) = Start(SimulatedMachine.ModesLaptop);
        hardware.FailWrites = true;
        session.Execute(new SetPlan(session.Plan with { Profile = Profile(hardware, Quiet) }));
        Run(session, 10);
        Assert.Equal(FanControlState.Faulted, session.State().Engine.Fans[0].State);
        Assert.Equal(FanMode.Automatic, hardware.ModeOf(Fan));
    }

    [Fact]
    public void Works_without_a_processor_temperature()
    {
        var (session, hardware) = Start(SimulatedMachine.ModesLaptop);
        foreach (var id in new[] { "cpu.package", "cpu.core1", "cpu.core2" }) hardware.RemoveSensor(id);
        session.Execute(new SetPlan(session.Plan with { Profile = Profile(hardware, Quiet) }));
        Run(session, 10);
        Assert.Equal(FanMode.Quiet, hardware.ModeOf(Fan));
    }

    [Fact]
    public void Only_two_modes_can_be_saved()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ModeSetting(FanMode.Automatic));
        var plan = new ControlPlan { Profile = new("p", "p", new Dictionary<string, FanSetting> { [Fan] = Quiet }) };
        var file = Path.GetTempFileName();
        try
        {
            var store = new PlanStore(file);
            store.Save(plan);
            Assert.Equal(Quiet, store.Load().Profile.Fans[Fan]);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
