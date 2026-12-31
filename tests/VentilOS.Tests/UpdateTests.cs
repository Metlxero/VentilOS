using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using VentilOS.Cli;
using VentilOS.Core.Control;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;
using VentilOS.Core.Updates;
using VentilOS.Simulator;

namespace VentilOS.Tests;

public class UpdateTests
{
    private static readonly UpdateManifest Good = new("0.2.0", "VentilOS-0.2.0-instalador.exe", new string('A', 64), 20270101);

    [Fact]
    public void Only_signed_and_sane_manifests_are_read()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var pub = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        string Sign(string text) => Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256));
        var text = Good.Write();
        Assert.Equal(Good, UpdateManifest.ReadSigned(text, Sign(text), pub));
        Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadSigned(text.Replace("0.2.0", "0.3.0"), Sign(text), pub));
        Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadSigned(text, Sign(text)));
        foreach (var bad in new[] { Good with { Installer = @"..\malo.exe" }, Good with { Version = "1.0" }, Good with { Sha256 = "" } })
        {
            var written = bad.Write();
            Assert.Throws<InvalidDataException>(() => UpdateManifest.ReadSigned(written, Sign(written), pub));
        }
    }

    [Theory]
    [InlineData("0.1.0", true)]
    [InlineData("0.2.0", false)]
    [InlineData("0.10.0", false)]
    public void Older_versions_are_never_offered(string current, bool newer) => Assert.Equal(newer, Good.IsNewerThan(current));

    [Fact]
    public async Task Command_line_reads_and_changes_only_what_was_allowed()
    {
        var name = "ventilos-cli-" + Guid.NewGuid().ToString("N")[..8];
        var machine = SimulatedMachine.Desktop;
        var clock = new SimulatedClock();
        using var session = new ControlSession(new SimulatedHardware(machine, clock), clock, true, new ControlPlan());
        var server = new FeedServer(() => new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous), session.Execute);
        using var stop = new CancellationTokenSource();
        var running = server.RunAsync(stop.Token);
        var support = new SupportReport(machine.Identity, SupportLevel.ControlAvailable, SupportReason.DesktopController, null, []);
        server.Publish(new HardwareReport("prueba", machine.Identity, true, support, null, machine.Sensors, machine.Fans, false, [], []));
        server.Publish(session.State());
        using var client = new FeedClient(name, TimeSpan.FromMilliseconds(100));

        async Task<(int Code, string Text)> Ask(params string[] args)
        {
            var output = new StringWriter();
            return (await Commands.RunAsync(args, client, output, output, TimeSpan.FromSeconds(10)), output.ToString());
        }

        Assert.Contains("RPM", (await Ask("estado")).Text);
        Assert.Contains("\"fans\"", (await Ask("estado", "--json")).Text);
        Assert.Equal(1, (await Ask("perfil", "turbo")).Code);
        Assert.Equal(3, (await Ask("perfil", "maximo")).Code);

        session.Execute(new SetPlan(new ControlPlan { ControlledFans = [.. machine.Fans.Where(f => f.CanRestore).Select(f => f.Id)] }));
        server.Publish(session.State());
        await Task.Delay(200);
        Assert.Equal(0, (await Ask("perfil", "máximo")).Code);
        Assert.Equal(BuiltInProfiles.MaximumId, session.Plan.Profile.Id);
        await stop.CancelAsync();
        await running;
    }
}
