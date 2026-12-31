using System.Text.Json;
using System.Text.RegularExpressions;
using VentilOS.Core.Laptops;
using VentilOS.Core.Machine;

namespace VentilOS.Catalogo;

/// <summary>Convierte los perfiles de NBFC-Linux al formato del programa y aparta los dudosos.</summary>
public static partial class Importer
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    // Tocan algo más que el ventilador, como la batería o la tarjeta gráfica.
    private static readonly string[] Delicate = ["battery", "gc6", "gaming mode", "custom mode"];

    public static (IReadOnlyList<LaptopProfile> Profiles, IReadOnlyList<string> Skipped) Import(string folder)
    {
        var profiles = new List<LaptopProfile>();
        var skipped = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(folder, "configs"), "*.json").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file), Lenient);
                var profile = Convert(name, document.RootElement);
                profile.Check();
                profiles.Add(profile);
            }
            catch (Exception e) when (e is InvalidDataException or JsonException or FormatException or InvalidOperationException or OverflowException)
            {
                skipped.Add($"{name}: {e.Message}");
            }
        }

        // Equivalencias que declara el propio proyecto de origen.
        using var aliases = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "model_support.json")), Lenient);
        foreach (var alias in aliases.RootElement.EnumerateObject())
        {
            var index = profiles.FindIndex(p => p.Model == alias.Value.GetString());
            if (index >= 0) profiles[index] = profiles[index] with { Names = [.. profiles[index].Names, alias.Name] };
        }

        return (profiles, skipped);
    }

    private static LaptopProfile Convert(string name, JsonElement root)
    {
        var words = Flag(root, "ReadWriteWords") ?? false;
        var fans = root.GetProperty("FanConfigurations").EnumerateArray().Select((f, i) => Fan(f, i, words)).ToArray();
        var writes = Items(root, "RegisterWriteConfigurations").Select(Write).ToArray();
        var declared = Text(root, "NotebookModel");
        var consistent = declared is not null && Agrees(name, declared);
        var delicate = writes.Any(w => Delicate.Any(d => w.Purpose?.Contains(d, StringComparison.OrdinalIgnoreCase) == true));
        // El nombre declarado suele ser el que muestra el BIOS, sin la marca. "4750" no vale por "4750G".
        string[] names = consistent && Digits().IsMatch(declared!) && Parts(declared!).All(Parts(name).Contains) ? [name, declared!] : [name];
        return new LaptopProfile(name, [.. names.DistinctBy(ModelName.Normalize)], Text(root, "Author") ?? "sin autor indicado",
            Number(root, "EcPollInterval") ?? 3000, !consistent || delicate, fans, writes);
    }

    private static EcFan Fan(JsonElement fan, int index, bool words)
    {
        if (fan.EnumerateObject().Any(p => p.Name.EndsWith("AcpiMethod", StringComparison.Ordinal) || p.Name.EndsWith("LuaCode", StringComparison.Ordinal)))
            throw new InvalidDataException("usa métodos ACPI o Lua, que aquí no se ejecutan");
        var (slowest, fastest) = (Required(fan, "MinSpeedValue"), Required(fan, "MaxSpeedValue"));
        var own = Flag(fan, "IndependentReadMinMaxValues") == true;
        return new EcFan(Text(fan, "FanDisplayName") ?? $"Ventilador {index + 1}",
            checked((byte)Required(fan, "ReadRegister")), checked((byte)Required(fan, "WriteRegister")),
            Flag(fan, "ReadWords") ?? words, Flag(fan, "WriteWords") ?? words, slowest, fastest,
            own ? Required(fan, "MinSpeedValueRead") : slowest, own ? Required(fan, "MaxSpeedValueRead") : fastest,
            Flag(fan, "ResetRequired") == true ? Required(fan, "FanSpeedResetValue") : null,
            [.. Items(fan, "FanSpeedPercentageOverrides").Select(o =>
            {
                var target = Text(o, "TargetOperation") ?? "ReadWrite";
                return new EcOverride(o.GetProperty("FanSpeedPercentage").GetDouble(), Required(o, "FanSpeedValue"), target.StartsWith("Read"), target.EndsWith("Write"));
            }).Where(o => o.Reading || o.Writing)]);
    }

    private static EcWrite Write(JsonElement write)
    {
        var mode = Text(write, "WriteMode") ?? "Set";
        if (mode is not ("Set" or "Or" or "And")) throw new InvalidDataException("usa métodos ACPI o Lua, que aquí no se ejecutan");
        if (Text(write, "ResetWriteMode") is { } back and not "Set") throw new InvalidDataException($"deshace con {back}");
        var occasion = Text(write, "WriteOccasion") ?? "OnInitialization";
        if (occasion is not ("OnInitialization" or "OnWriteFanSpeed")) throw new InvalidDataException($"escribe en {occasion}");
        return new EcWrite(checked((byte)Required(write, "Register")), checked((byte)Required(write, "Value")), Enum.Parse<EcOperation>(mode),
            occasion == "OnWriteFanSpeed", Flag(write, "ResetRequired") == true ? checked((byte)Required(write, "ResetValue")) : null,
            Text(write, "Description") is { Length: > 0 } text ? text.Trim() : null);
    }

    /// <summary>
    /// El nombre del archivo y el declarado dentro hablan del mismo equipo. Hay perfiles copiados de otro
    /// modelo sin decirlo: esos no se usan hasta que alguien los revise.
    /// </summary>
    public static bool Agrees(string file, string declared)
    {
        static string Squash(string s) => string.Concat(ModelName.Normalize(s).Where(char.IsAsciiLetterOrDigit));
        var (a, b) = (Squash(file), Squash(declared));
        if (Digits().IsMatch(b) && (a.Contains(b) || b.Contains(a))) return true;
        var known = Parts(file);
        var parts = Parts(declared);
        return parts.Length > 0 && parts.All(p => known.Contains(p)
            // Lenovo se presenta con un código de máquina, como 20N2CTO1WW, en vez del nombre comercial.
            || (known.Contains("LENOVO") && LenovoCode().IsMatch(p)));
    }

    // La marca escrita en el archivo se conserva solo para reconocer a Lenovo.
    private static string[] Parts(string name) => [.. Separators().Split(ModelName.Normalize(name)).Where(p => Digits().IsMatch(p) || p == "LENOVO")
        .Where((p, i) => p != "LENOVO" || i == 0)];

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool? Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
    private static int? Number(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
    private static int Required(JsonElement e, string name) => Number(e, name) ?? throw new InvalidDataException($"falta {name}");
    private static IEnumerable<JsonElement> Items(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    [GeneratedRegex(@"\d")] private static partial Regex Digits();
    [GeneratedRegex(@"[\s_,()\-/]+")] private static partial Regex Separators();
    [GeneratedRegex(@"^\d[0-9A-Z]{3,9}$")] private static partial Regex LenovoCode();
}
