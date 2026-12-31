using System.IO.Pipes;
using System.Text;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;

namespace VentilOS.Tests;

public class FeedTests
{
    private static readonly HardwareReport Report = new("0.1.0", new("HP", "HP Prueba", "1234", "F.01", FormFactor.Laptop), true,
        new ModelCatalog([]).Evaluate(new("HP", "HP Prueba", "1234", "F.01", FormFactor.Laptop)),
        new ControlMethod("m", "s", "a", [new("Registro 1", "0 a 9", "p", "r")]),
        [new("cpu", "Procesador", SensorKind.Temperature, ComponentKind.Cpu, true)],
        [new("fan", "Ventilador", FanKind.Fan, false, false, true, 0)], false, [], ["nota"]);

    private static ControlState State(double value)
    {
        var engine = new EngineState(DateTimeOffset.UtcNow,
            [new(Report.Sensors[0], value, Core.Safety.SensorHealth.Healthy, new(value, value, value))],
            [new(Report.Fans[0], 2100, null, null, FanControlState.ReadOnly, false, null)], false, false);
        return new(engine, new ControlPlan { Profile = Profile }, Profile.Fans, []);
    }

    private static readonly SensorMix Mix = new(MixMode.Maximum, [new("cpu")]);

    private static readonly FanProfile Profile = new("p", "P", new Dictionary<string, FanSetting>
    {
        ["a"] = new FixedSetting(40), ["b"] = AutomaticSetting.Instance, ["c"] = new QuietSetting(70, Mix),
        ["d"] = new CurveSetting(new FanCurve([new(40, 30), new(80, 100)]), Mix),
    });

    private static string NewName() => "ventilos-" + Guid.NewGuid().ToString("N")[..8];

    private static FeedServer Server(string name, Func<ControlCommand, CommandResult>? execute = null) => new(() => new NamedPipeServerStream(
        name, PipeDirection.InOut, FeedServer.MaximumClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous),
        execute ?? (_ => CommandResult.Accepted));

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task Readings_reach_every_client_and_survive_a_restart()
    {
        var name = NewName();
        using var first = new FeedClient(name, TimeSpan.FromMilliseconds(100));
        using var second = new FeedClient(name, TimeSpan.FromMilliseconds(100));
        await Until(() => first.State.Status == FeedStatus.Unavailable);

        for (var round = 0; round < 2; round++)
        {
            using var stop = new CancellationTokenSource();
            var server = Server(name);
            var running = server.RunAsync(stop.Token);
            await Until(() => server.HasClients);
            server.Publish(Report);
            server.Publish(State(50 + round));
            foreach (var client in new[] { first, second })
            {
                await Until(() => client.State.Control?.Engine.Sensors[0].Value == 50 + round);
                Assert.Equal(FeedStatus.Connected, client.State.Status);
                Assert.Equal("HP Prueba", client.State.Report!.Machine.Model);
                Assert.Equal(2100, client.State.Control!.Engine.Fans[0].Rpm);
            }

            await stop.CancelAsync();
            await running.WaitAsync(TimeSpan.FromSeconds(5));
            await Until(() => first.State is { Status: not FeedStatus.Connected, Control: null });
        }
    }

    [Fact]
    public async Task Closing_the_app_frees_its_place()
    {
        var name = NewName();
        using var stop = new CancellationTokenSource();
        var server = Server(name);
        var running = server.RunAsync(stop.Token);
        server.Publish(Report);
        server.Publish(State(40));
        for (var i = 0; i < FeedServer.MaximumClients * 2; i++)
        {
            using var client = new FeedClient(name, TimeSpan.FromMilliseconds(100));
            await Until(() => client.State.Status == FeedStatus.Connected);
            client.Dispose();
            await Until(() =>
            {
                server.Publish(State(40));
                return !server.HasClients;
            });
        }

        await stop.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData("no es json\n")]
    [InlineData("null\n")]
    [InlineData("""{"version":3}""" + "\n")]
    [InlineData("""{"version":3,"report":{"serviceVersion":"1"}}""" + "\n")]
    public void Broken_messages_are_rejected(string line) =>
        Assert.Throws<InvalidDataException>(() => FeedProtocol.Read(Encoding.UTF8.GetBytes(line)));

    [Fact]
    public void Duplicated_identifiers_are_rejected()
    {
        var line = FeedProtocol.Write(new FeedMessage(FeedProtocol.Version, Report with { Sensors = [.. Report.Sensors, .. Report.Sensors] }));
        Assert.Throws<InvalidDataException>(() => FeedProtocol.Read(line));
    }

    [Theory]
    [InlineData("""{"version":99,"otro":true}""", FeedStatus.Incompatible)]
    [InlineData("basura", FeedStatus.Unavailable)]
    public async Task Client_reports_a_service_it_cannot_understand(string line, FeedStatus expected)
    {
        var name = NewName();
        await using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var client = new FeedClient(name, TimeSpan.FromMilliseconds(300));
        await pipe.WaitForConnectionAsync();
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
        await Until(() => client.State.Status == expected);
    }

    [Fact]
    public async Task Commands_arrive_whole_and_the_new_state_comes_before_the_reply()
    {
        var name = NewName();
        var received = new System.Collections.Concurrent.ConcurrentQueue<ControlCommand>();
        FeedServer? server = null;
        server = Server(name, command =>
        {
            received.Enqueue(command);
            server!.Publish(State(70 + received.Count));
            return command is StopRun ? CommandResult.UnknownFan : CommandResult.Accepted;
        });
        using var stop = new CancellationTokenSource();
        var running = server.RunAsync(stop.Token);
        server.Publish(Report);
        server.Publish(State(40));
        using var client = new FeedClient(name, TimeSpan.FromMilliseconds(100));
        await Until(() => client.State.Status == FeedStatus.Connected);

        ControlCommand[] commands =
        [
            new SetPlan(new ControlPlan { ControlledFans = ["a"], Profile = Profile, Setups = new Dictionary<string, FanSetup> { ["a"] = new(true, true, new(30, 25, 1800)) } }),
            new TrySetting("a", Profile.Fans["d"]), new KeepSetting("a"), new UndoSetting("a"), new StartRun("a", FanRunKind.Calibrate), new UseCatalog("c", "f"), new StopRun("x"),
        ];
        for (var i = 0; i < commands.Length; i++)
        {
            var number = client.Send(commands[i]);
            await Until(() => client.State.Reply?.Number == number);
            Assert.Equal(71 + i, client.State.Control!.Engine.Sensors[0].Value);
        }

        Assert.Equal(CommandResult.UnknownFan, client.State.Reply!.Result);
        Assert.Equal(commands.Select(c => c.GetType()), received.Select(c => c.GetType()));
        var plan = Assert.IsType<SetPlan>(received.First()).Plan;
        Assert.Equal(new FanSetup(true, true, new(30, 25, 1800)), plan.Setups["a"]);
        Assert.Equal(70, Assert.IsType<QuietSetting>(plan.Profile.Fans["c"]).Limit);
        Assert.Equal(40, Assert.IsType<FixedSetting>(plan.Profile.Fans["a"]).Percent);
        await stop.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    /// <summary>Lo que podría enviar un programa malicioso con la sesión abierta.</summary>
    [Theory]
    [InlineData("basura")]
    [InlineData("""{"version":1,"number":1,"command":{"$type":"keep","fanId":"a"}}""")]
    [InlineData("""{"version":3,"number":1}""")]
    [InlineData("""{"version":3,"number":1,"command":{"$type":"escribirRegistro","register":47,"value":1}}""")]
    [InlineData("""{"version":3,"number":1,"command":{"$type":"try","fanId":"a","setting":{"mode":"fixed","percent":900}}}""")]
    [InlineData("""{"version":3,"number":1,"command":{"$type":"plan","plan":{"controlledFans":[null]}}}""")]
    public async Task Invalid_commands_close_the_connection_and_do_nothing(string line)
    {
        Assert.Throws<InvalidDataException>(() => FeedProtocol.ReadCommand(Encoding.UTF8.GetBytes(line)));

        var name = NewName();
        var executed = 0;
        var server = Server(name, _ => { executed++; return CommandResult.Accepted; });
        using var stop = new CancellationTokenSource();
        var running = server.RunAsync(stop.Token);
        await using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await pipe.ConnectAsync(5000);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
            Assert.Equal(0, await pipe.ReadAsync(new byte[1]).AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        }

        await Until(() => !server.HasClients);
        Assert.Equal(0, executed);
        await stop.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Endless_lines_are_cut()
    {
        using var stream = new MemoryStream(new byte[FeedProtocol.MaximumLine + 100_000]);
        await Assert.ThrowsAsync<InvalidDataException>(async () => await new LineReader(stream).ReadAsync(CancellationToken.None));
    }
}
