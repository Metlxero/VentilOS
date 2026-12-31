using System.IO.Pipes;
using System.Text;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;

namespace VentilOS.Tests;

public class FeedTests
{
    private static readonly HardwareReport Report = new("0.1.0", new("HP", "HP Prueba", "1234", "F.01", FormFactor.Laptop), true,
        [new("cpu", "Procesador", SensorKind.Temperature, ComponentKind.Cpu, true)],
        [new("fan", "Ventilador", FanKind.Fan, false, false, true, 0)], ["nota"]);

    private static HardwareSnapshot Snapshot(double value) => new(DateTimeOffset.UtcNow,
        new Dictionary<string, SensorReading> { ["cpu"] = new(value, DateTimeOffset.UtcNow) },
        new Dictionary<string, FanReading> { ["fan"] = new(2100, null) });

    private static string NewName() => "ventilos-" + Guid.NewGuid().ToString("N")[..8];

    private static FeedServer Server(string name) => new(() => new NamedPipeServerStream(
        name, PipeDirection.Out, FeedServer.MaximumClients, PipeTransmissionMode.Byte, PipeOptions.Asynchronous));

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
            server.Publish(Snapshot(50 + round));
            foreach (var client in new[] { first, second })
            {
                await Until(() => client.State.Snapshot?.Sensors["cpu"].Value == 50 + round);
                Assert.Equal(FeedStatus.Connected, client.State.Status);
                Assert.Equal("HP Prueba", client.State.Report!.Machine.Model);
                Assert.Equal(2100, client.State.Snapshot!.Fans["fan"].Rpm);
            }

            await stop.CancelAsync();
            await running.WaitAsync(TimeSpan.FromSeconds(5));
            await Until(() => first.State is { Status: not FeedStatus.Connected, Snapshot: null });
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
        for (var i = 0; i < FeedServer.MaximumClients * 2; i++)
        {
            using var client = new FeedClient(name, TimeSpan.FromMilliseconds(100));
            await Until(() => client.State.Status == FeedStatus.Connected);
            client.Dispose();
            await Until(() =>
            {
                server.Publish(Snapshot(40));
                return !server.HasClients;
            });
        }

        await stop.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData("no es json\n")]
    [InlineData("null\n")]
    [InlineData("""{"version":1}""" + "\n")]
    [InlineData("""{"version":1,"report":{"serviceVersion":"1"}}""" + "\n")]
    public void Broken_messages_are_rejected(string line) =>
        Assert.Throws<InvalidDataException>(() => FeedProtocol.Read(Encoding.UTF8.GetBytes(line)));

    [Fact]
    public void Duplicated_identifiers_are_rejected()
    {
        var line = FeedProtocol.Write(new FeedMessage(1, Report with { Sensors = [.. Report.Sensors, .. Report.Sensors] }, null));
        Assert.Throws<InvalidDataException>(() => FeedProtocol.Read(line));
    }

    [Theory]
    [InlineData("""{"version":99,"otro":true}""", FeedStatus.Incompatible)]
    [InlineData("basura", FeedStatus.Unavailable)]
    public async Task Client_reports_a_service_it_cannot_understand(string line, FeedStatus expected)
    {
        var name = NewName();
        await using var pipe = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var client = new FeedClient(name, TimeSpan.FromMilliseconds(300));
        await pipe.WaitForConnectionAsync();
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
        await Until(() => client.State.Status == expected);
    }

    [Fact]
    public void Remote_hardware_never_writes()
    {
        using var client = new FeedClient(NewName());
        var hardware = new FeedHardware(client, Report);
        Assert.Throws<NotSupportedException>(() => hardware.SetFanPercent("fan", 50));
        Assert.Throws<NotSupportedException>(() => hardware.RestoreAutomatic("fan"));
        Assert.Empty(hardware.Read().Sensors);
    }
}
