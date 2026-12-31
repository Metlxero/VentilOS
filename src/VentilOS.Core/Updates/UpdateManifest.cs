using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VentilOS.Core.Laptops;

namespace VentilOS.Core.Updates;

/// <summary>Qué hay publicado. Va firmado: el instalador se comprueba con la huella que trae.</summary>
/// <param name="CatalogVersion">Versión del catálogo de laptops publicado junto al programa.</param>
public sealed partial record UpdateManifest(string Version, string Installer, string Sha256, int CatalogVersion)
{
    public const string FileName = "version.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
    };

    public string Write() => JsonSerializer.Serialize(this, Json) + "\n";

    public bool IsNewerThan(string current) => System.Version.Parse(Version) > System.Version.Parse(current);

    /// <exception cref="InvalidDataException">La firma o el contenido no son válidos.</exception>
    public static UpdateManifest ReadSigned(string text, string signature, string publicKey = Signatures.PublicKey)
    {
        if (!Signatures.IsValid(Encoding.UTF8.GetBytes(text), signature, publicKey)) throw new InvalidDataException("La firma no es válida.");
        try
        {
            var manifest = JsonSerializer.Deserialize<UpdateManifest>(text, Json);
            if (manifest is null || !Numbers().IsMatch(manifest.Version) || !SafeName().IsMatch(manifest.Installer) || !Hash().IsMatch(manifest.Sha256))
                throw new InvalidDataException("Los datos de la versión no son válidos.");
            return manifest;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Los datos de la versión no son válidos.", e);
        }
    }

    [GeneratedRegex(@"^\d{1,5}\.\d{1,5}\.\d{1,5}\z")] private static partial Regex Numbers();
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.\-]{0,80}\.exe\z")] private static partial Regex SafeName();
    [GeneratedRegex(@"^[0-9A-F]{64}\z")] private static partial Regex Hash();
}
