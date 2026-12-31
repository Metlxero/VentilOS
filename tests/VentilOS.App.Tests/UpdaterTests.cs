using System.Net;
using System.Security.Cryptography;
using System.Text;
using VentilOS.App.Services;
using VentilOS.Core.Updates;

namespace VentilOS.App.Tests;

public sealed class UpdaterTests : IDisposable
{
    private sealed class Site(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            Assert.Equal("https", request.RequestUri!.Scheme);
            Assert.Equal("", request.RequestUri.Query);
            var name = request.RequestUri.Segments[^1];
            Asked.Add(name);
            return Task.FromResult(files.TryGetValue(name, out var content)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) } : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private readonly string _folder = Directory.CreateTempSubdirectory("ventilos-act-").FullName;
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly byte[] _installer = Encoding.UTF8.GetBytes("instalador de mentira");

    private (Updater, Site) Publish(string version, Action<Dictionary<string, byte[]>>? change = null)
    {
        var manifest = Encoding.UTF8.GetBytes(new UpdateManifest(version, "VentilOS.exe", Convert.ToHexString(SHA256.HashData(_installer)), 20270101).Write());
        var files = new Dictionary<string, byte[]>
        {
            ["version.json"] = manifest, ["version.json.sig"] = Encoding.UTF8.GetBytes(Convert.ToBase64String(_key.SignData(manifest, HashAlgorithmName.SHA256))),
            ["VentilOS.exe"] = _installer, ["laptops.json"] = "{}"u8.ToArray(), ["laptops.json.sig"] = "firma"u8.ToArray(),
        };
        change?.Invoke(files);
        var site = new Site(files);
        return (new Updater(new HttpClient(site), "0.1.0", _folder, Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo())), site);
    }

    [Fact]
    public async Task New_version_is_offered_verified_and_run()
    {
        var (updater, site) = Publish("0.2.0");
        Assert.True(await updater.CheckAsync(20270101, TestContext.Current.CancellationToken));
        Assert.Equal("0.2.0", updater.Available!.Version);
        Assert.Null(updater.Catalog);
        Assert.DoesNotContain("VentilOS.exe", site.Asked);
        string? opened = null;
        Assert.Equal(SetupResult.Done, await updater.InstallAsync(path => { opened = path; return true; }));
        Assert.Equal(_installer, File.ReadAllBytes(opened!));
        Assert.Equal(SetupResult.Declined, await updater.InstallAsync(_ => false));
    }

    [Fact]
    public async Task Changed_installer_is_never_run()
    {
        var (updater, _) = Publish("0.2.0", files => files["VentilOS.exe"] = "otro"u8.ToArray());
        await updater.CheckAsync(null, TestContext.Current.CancellationToken);
        Assert.Equal(SetupResult.Failed, await updater.InstallAsync(_ => throw new InvalidOperationException("No debía abrirse.")));
    }

    [Fact]
    public async Task Nothing_is_offered_without_a_valid_signature_or_connection()
    {
        var (forged, _) = Publish("0.2.0", files => files["version.json.sig"] = "AAAA"u8.ToArray());
        Assert.False(await forged.CheckAsync(null, TestContext.Current.CancellationToken));
        Assert.Null(forged.Available);
        var (missing, _) = Publish("0.2.0", files => files.Clear());
        Assert.False(await missing.CheckAsync(null, TestContext.Current.CancellationToken));
        var (same, _) = Publish("0.1.0");
        Assert.True(await same.CheckAsync(1, TestContext.Current.CancellationToken));
        Assert.Null(same.Available);
        Assert.Equal("{}", same.Catalog!.Value.Text);
    }

    public void Dispose()
    {
        _key.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
