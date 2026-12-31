using System.Text.Json;
using System.Text.Json.Serialization;

namespace VentilOS.Core.Configuration;

public enum ConfigLoadOutcome { Loaded, FirstRun, RecoveredFromBackup, ResetToDefaults }

/// <summary>Guarda la configuración con una copia de respaldo y se recupera si el archivo se daña.</summary>
public sealed class ConfigStore(string path)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        RespectNullableAnnotations = true,
    };

    private string BackupPath => path + ".bak";

    public (AppConfig Config, ConfigLoadOutcome Outcome) Load()
    {
        if (!File.Exists(path) && !File.Exists(BackupPath)) return (new AppConfig(), ConfigLoadOutcome.FirstRun);
        if (TryRead(path) is { } config) return (config, ConfigLoadOutcome.Loaded);

        // Se conserva el archivo dañado para poder revisarlo.
        if (File.Exists(path)) File.Move(path, path + ".corrupt", overwrite: true);
        if (TryRead(BackupPath) is not { } backup) return (new AppConfig(), ConfigLoadOutcome.ResetToDefaults);
        Save(backup);
        return (backup, ConfigLoadOutcome.RecoveredFromBackup);
    }

    public void Save(AppConfig config) => WriteSafely(path, Export(config));

    /// <summary>Escribe aparte y reemplaza al final: un corte de luz no deja el archivo a medias.</summary>
    internal static void WriteSafely(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
        else File.Move(temporary, path);
    }

    internal static string Format<T>(T value) => JsonSerializer.Serialize(value, Json);

    /// <exception cref="InvalidDataException">El texto no se entiende.</exception>
    internal static T Parse<T>(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(text, Json) ?? throw new InvalidDataException("Archivo vacío.");
        }
        catch (Exception e) when (e is JsonException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("El archivo no es válido: " + e.Message, e);
        }
    }

    public static string Export(AppConfig config) => Format(config);

    /// <exception cref="InvalidDataException">El texto no es una configuración válida.</exception>
    public static AppConfig Import(string text)
    {
        var config = Parse<AppConfig>(text);
        if (config.SchemaVersion != AppConfig.CurrentSchema)
            throw new InvalidDataException($"Versión de configuración no compatible: {config.SchemaVersion}.");
        if (config.CustomProfiles.Any(p => p is null || string.IsNullOrWhiteSpace(p.Id) || p.Fans is null || p.Fans.Values.Any(f => f is null))
            || config.CustomProfiles.DistinctBy(p => p.Id).Count() != config.CustomProfiles.Count)
            throw new InvalidDataException("Hay perfiles inválidos o repetidos.");
        if (config.Rules.Any(r => r is null || string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.ProfileId))
            || config.ThermalResults.Any(r => r?.Temperatures is null or { Count: 0 }))
            throw new InvalidDataException("Hay reglas o pruebas inválidas.");
        return config;
    }

    // Un archivo bloqueado o sin permisos no está dañado: ese error llega a quien llama.
    private static AppConfig? TryRead(string file)
    {
        try
        {
            return Import(File.ReadAllText(file));
        }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException)
        {
            return null;
        }
    }
}
