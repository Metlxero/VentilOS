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

    public void Save(AppConfig config)
    {
        var text = Export(config);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        // Se escribe aparte y se reemplaza al final: un corte de luz no deja el archivo a medias.
        var temporary = path + ".tmp";
        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(System.Text.Encoding.UTF8.GetBytes(text));
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(path)) File.Replace(temporary, path, BackupPath);
        else File.Move(temporary, path);
    }

    public static string Export(AppConfig config) => JsonSerializer.Serialize(config, Json);

    /// <exception cref="InvalidDataException">El texto no es una configuración válida.</exception>
    public static AppConfig Import(string text)
    {
        try
        {
            var config = JsonSerializer.Deserialize<AppConfig>(text, Json) ?? throw new InvalidDataException("Archivo vacío.");
            if (config.SchemaVersion != AppConfig.CurrentSchema)
                throw new InvalidDataException($"Versión de configuración no compatible: {config.SchemaVersion}.");
            if (config.CustomProfiles.Any(p => p is null || string.IsNullOrWhiteSpace(p.Id) || p.Fans is null || p.Fans.Values.Any(f => f is null))
                || config.CustomProfiles.DistinctBy(p => p.Id).Count() != config.CustomProfiles.Count)
                throw new InvalidDataException("Hay perfiles inválidos o repetidos.");
            return config;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("La configuración no es válida: " + e.Message, e);
        }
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
