using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VentilOS.Core.Machine;

namespace VentilOS.Core.Laptops;

/// <summary>Perfiles de laptops con su origen y su fecha.</summary>
/// <param name="Version">Fecha del origen, como AAAAMMDD. Un catálogo más viejo nunca sustituye a uno nuevo.</param>
public sealed record LaptopCatalog(int Version, string Source, string License, IReadOnlyList<LaptopProfile> Profiles)
{
    public const string FileName = "laptops.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>El que viaja dentro del programa.</summary>
    public static LaptopCatalog BuiltIn => Embedded.Value;

    private static readonly Lazy<LaptopCatalog> Embedded = new(Load);

    public ModelCatalog ToModels() => new(Profiles.Select(p => p.ToEntry(Source)));

    /// <summary>Cambia si cambia lo que el perfil escribe. Un permiso solo vale para lo que se mostró.</summary>
    public static string KeyOf(LaptopProfile profile) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { profile.Fans, profile.Writes }, Json)))[..16];

    public LaptopProfile? Find(CatalogEntry entry) => Profiles.SingleOrDefault(p => p.Model == entry.Model);

    public string Write()
    {
        // Un perfil por línea: así los cambios entre versiones se pueden revisar.
        var text = new StringBuilder();
        var head = JsonSerializer.Serialize(this with { Profiles = [] }, Json);
        text.Append(head[..head.LastIndexOf('[')]).Append("[\n");
        text.AppendJoin(",\n", Profiles.Select(p => JsonSerializer.Serialize(p, Json)));
        return text.Append("\n]}\n").ToString();
    }

    /// <exception cref="InvalidDataException">El catálogo no es válido.</exception>
    public static LaptopCatalog Read(string text)
    {
        try
        {
            var catalog = JsonSerializer.Deserialize<LaptopCatalog>(text, Json) ?? throw new InvalidDataException("Catálogo vacío.");
            foreach (var profile in catalog.Profiles) profile.Check();
            if (catalog.Profiles.DistinctBy(p => p.Model).Count() != catalog.Profiles.Count) throw new InvalidDataException("Hay modelos repetidos.");
            return catalog;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or NullReferenceException)
        {
            throw new InvalidDataException("El catálogo no es válido: " + e.Message, e);
        }
    }

    /// <summary>Acepta un catálogo descargado solo si lo firmó el proyecto.</summary>
    /// <exception cref="InvalidDataException">La firma o el contenido no son válidos.</exception>
    public static LaptopCatalog ReadSigned(string text, string signature)
    {
        if (!Signatures.IsValid(Encoding.UTF8.GetBytes(text), signature)) throw new InvalidDataException("La firma del catálogo no es válida.");
        return Read(text);
    }

    private static LaptopCatalog Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(FileName)
            ?? throw new InvalidOperationException("Falta el catálogo de laptops.");
        using var reader = new StreamReader(stream);
        return Read(reader.ReadToEnd());
    }
}

/// <summary>Firma de lo que se descarga. La clave privada nunca está en el repositorio.</summary>
public static class Signatures
{
    /// <summary>Clave pública ECDSA P-256 del proyecto.</summary>
    public const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEW+mC+65kZ72aeq+FnHmPGC2j+RElkUdc+yq+Vjd+NoMwpF6nIUK/DtH3LCCrdy731obD/1y2F24+KO4UnYd/NQ==";

    public static bool IsValid(byte[] data, string signature, string publicKey = PublicKey)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(data, Convert.FromBase64String(signature.Trim()), HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return false;
        }
    }
}
