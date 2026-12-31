using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Safety;
using VentilOS.Service;

namespace VentilOS.Tests;

public class GuardTests
{
    private sealed class Log : IOwnershipLog
    {
        public readonly HashSet<string> Fans = [];
        public IReadOnlyCollection<string> Read() => [.. Fans];
        public void Add(string fanId) => Fans.Add(fanId);
        public void Remove(string fanId) => Fans.Remove(fanId);
    }

    private sealed class Driver(bool any, Log log) : IFanDriver
    {
        public readonly List<string> Calls = [];
        public bool Fails;
        public bool RestoresFromAnyProcess => any;
        public void Set(string fanId, double percent)
        {
            Assert.Contains(fanId, log.Fans);
            if (Fails) throw new IOException();
            Calls.Add($"{fanId}={percent}");
        }
        public void Restore(string fanId)
        {
            if (Fails) throw new IOException();
            Calls.Add($"{fanId}=auto");
        }
    }

    [Fact]
    public void Fan_is_noted_before_moving_and_until_it_is_really_restored()
    {
        var log = new Log();
        var driver = new Driver(false, log);
        var watched = 0;
        var guard = new GuardedFans(_ => driver, log, () => watched++);
        guard.Set("a", 40);
        driver.Fails = true;
        Assert.Throws<IOException>(() => guard.Restore("a"));
        Assert.Contains("a", log.Fans);
        driver.Fails = false;
        guard.Restore("a");
        Assert.Empty(log.Fans);
        Assert.Equal(["a=40", "a=auto"], driver.Calls);
        Assert.Equal(1, watched);
    }

    [Fact]
    public void Without_a_watchdog_nothing_moves()
    {
        var log = new Log();
        var driver = new Driver(false, log);
        var guard = new GuardedFans(_ => driver, log, () => throw new IOException());
        Assert.Throws<IOException>(() => guard.Set("a", 40));
        Assert.Empty(driver.Calls);
        Assert.Empty(log.Fans);
    }

    /// <summary>Tras un cierre inesperado, el modo original de la placa ya no se conoce.</summary>
    [Fact]
    public void Board_fan_left_behind_stays_at_full_speed_until_restart()
    {
        var log = new Log { Fans = { "a" } };
        var driver = new Driver(false, log);
        var guard = new GuardedFans(_ => driver, log);
        guard.Recover();
        guard.Set("a", 50);
        guard.Restore("a");
        Assert.Equal(["a=100", "a=50", "a=100"], driver.Calls);
        Assert.True(guard.NeedsRestart);
        Assert.Contains("a", log.Fans);
    }

    [Fact]
    public void Other_fans_left_behind_go_back_to_automatic_as_soon_as_they_appear()
    {
        var log = new Log { Fans = { "a" } };
        var driver = new Driver(true, log);
        var available = false;
        var guard = new GuardedFans(_ => available ? driver : null, log);
        guard.Recover();
        Assert.True(guard.NeedsRestart);
        available = true;
        guard.Recover();
        Assert.False(guard.NeedsRestart);
        Assert.Equal(["a=auto"], driver.Calls);
        Assert.Empty(log.Fans);
    }

    private sealed class Input(BlockingLines lines) : TextReader
    {
        public override string? ReadLine() => lines.Take();
    }

    private sealed class BlockingLines
    {
        private readonly System.Collections.Concurrent.BlockingCollection<string?> _lines = [];
        public void Add(string? line) => _lines.Add(line);
        public string? Take() => _lines.Take();
    }

    [Theory]
    [InlineData("fin", 0, false)]
    [InlineData(null, 1, true)]
    [InlineData("silencio", 1, true)]
    public async Task Watchdog_acts_only_when_the_service_fails(string? last, int expected, bool recovers)
    {
        var lines = new BlockingLines();
        var steps = new List<string>();
        // Margen amplio: en una máquina cargada las pausas de abajo duran mucho más de lo pedido.
        var running = Task.Factory.StartNew(() => Watchdog.Run(new Input(lines), () => steps.Add("cerrar"), () => steps.Add("recuperar"), TimeSpan.FromSeconds(1)),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        for (var i = 0; i < 10; i++)
        {
            lines.Add("bien");
            await Task.Delay(40);
        }

        Assert.False(running.IsCompleted);
        if (last != "silencio") lines.Add(last);
        Assert.Equal(expected, await running.WaitAsync(TimeSpan.FromSeconds(15)));
        Assert.Equal(recovers ? ["cerrar", "recuperar"] : [], steps);
    }

    [Fact]
    public void Plan_survives_a_restart_and_a_damaged_one_means_automatic()
    {
        var folder = Directory.CreateTempSubdirectory("ventilos-plan-").FullName;
        try
        {
            var path = Path.Combine(folder, "Datos", "plan.json");
            var store = new PlanStore(path);
            Assert.Empty(store.Load().ControlledFans);
            store.Save(new ControlPlan
            {
                MachineFingerprint = "x", ControlledFans = ["a"], Profile = new("p", "P", new Dictionary<string, FanSetting> { ["a"] = new FixedSetting(45) }),
                Setups = new Dictionary<string, FanSetup> { ["a"] = new(IsTested: true, Measurement: new(20, null, 1500)) },
            });
            var plan = store.Load();
            Assert.Equal(new FixedSetting(45), plan.Profile.Fans["a"]);
            Assert.Equal(20, plan.Setups["a"].Measurement!.StartPercent);
            Assert.Empty(plan.ForMachine("otra").ControlledFans);

            foreach (var broken in new[] { "", "{", """{"controlledFans":[null]}""", """{"profile":{"id":"p","name":"P","fans":{"a":{"mode":"fixed","percent":-5}}}}""" })
            {
                File.WriteAllText(path, broken);
                Assert.Empty(store.Load().ControlledFans);
                Assert.Equal(BuiltInProfiles.AutomaticId, store.Load().Profile.Id);
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
