using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using VentilOS.Core;
using VentilOS.Core.Laptops;
using VentilOS.Core.Updates;

namespace VentilOS.App.Services;

/// <summary>
/// Mira si hay una versión nueva en GitHub. No envía ningún dato del equipo, y no instala nada sin que
/// la persona lo pida.
/// </summary>
public sealed class Updater(HttpClient http, string current, string folder, string publicKey = Signatures.PublicKey) : IDisposable
{
    private const string Latest = AppInfo.Repository + "/releases/latest/download/";
    private const int MaximumText = 4 * 1024 * 1024;
    private const long MaximumInstaller = 400L * 1024 * 1024;

    public static Updater Create(string folder)
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20), MaxResponseContentBufferSize = MaximumText };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.Name);
        return new Updater(http, CurrentVersion, folder);
    }

    public static string CurrentVersion => typeof(Updater).Assembly.GetName().Version!.ToString(3);

    /// <summary>Versión nueva y comprobada. Null si no hay o no se pudo consultar.</summary>
    public UpdateManifest? Available { get; private set; }

    /// <summary>Catálogo de laptops más nuevo que el del servicio, con su firma.</summary>
    public (string Text, string Signature)? Catalog { get; private set; }

    /// <returns>Falso si no se pudo consultar.</returns>
    public async Task<bool> CheckAsync(int? catalogVersion, CancellationToken stop = default)
    {
        try
        {
            var manifest = UpdateManifest.ReadSigned(await Text(UpdateManifest.FileName, stop), await Text(UpdateManifest.FileName + ".sig", stop), publicKey);
            Available = manifest.IsNewerThan(current) ? manifest : null;
            Catalog = manifest.CatalogVersion > catalogVersion
                ? (await Text(LaptopCatalog.FileName, stop), await Text(LaptopCatalog.FileName + ".sig", stop)) : null;
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException or IOException)
        {
            return false;
        }
    }

    /// <summary>Descarga el instalador, comprueba su huella y lo abre. Windows pide permiso de administrador.</summary>
    public async Task<SetupResult> InstallAsync(Func<string, bool>? run = null)
    {
        if (Available is not { } manifest) return SetupResult.Failed;
        var path = Path.Combine(folder, manifest.Installer);
        try
        {
            Directory.CreateDirectory(folder);
            using (var response = await http.GetAsync($"{AppInfo.Repository}/releases/download/v{manifest.Version}/{manifest.Installer}", HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync();
                await using var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                var buffer = new byte[128 * 1024];
                for (int read; (read = await source.ReadAsync(buffer)) > 0;)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    if (target.Length > MaximumInstaller) throw new InvalidDataException("El archivo es demasiado grande.");
                }
            }

            // Queda abierto hasta que arranca: nadie puede cambiarlo después de comprobarlo.
            await using var installer = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (Convert.ToHexString(await SHA256.HashDataAsync(installer)) != manifest.Sha256) throw new InvalidDataException("La huella no coincide.");
            return (run ?? Run)(path) ? SetupResult.Done : SetupResult.Declined;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return SetupResult.Failed;
        }
    }

    public void Dispose() => http.Dispose();

    private Task<string> Text(string name, CancellationToken stop) => http.GetStringAsync(Latest + name, stop);

    private static bool Run(string path)
    {
        try
        {
            // Sin preguntas: la persona ya aceptó. Al terminar, el instalador abre otra vez el programa.
            using var process = Process.Start(new ProcessStartInfo(path, "/SILENT") { UseShellExecute = true });
            return process is not null;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
