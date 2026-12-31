using System.Management;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using VentilOS.Core.Laptops;

namespace VentilOS.Windows;

/// <summary>
/// Datos para estudiar un equipo que todavía no se puede controlar: dónde guarda su firmware lo del ventilador,
/// qué funciones publica el fabricante y qué controlador usa el disco. Solo consulta: no llama a ninguna
/// función del fabricante ni lee números de serie.
/// </summary>
[SupportedOSPlatform("windows")]
public static class Survey
{
    private const int MaximumClasses = 40;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    /// <summary>Tablas de solo lectura de Lenovo: ventiladores que hay, y su mínimo y máximo.</summary>
    private static readonly string[] Tables = ["LENOVO_FAN_TEST_DATA", "LENOVO_CAPABILITY_DATA_00"];

    /// <param name="firmware">Null si el ventilador ya se controla, o no es una laptop.</param>
    public static IReadOnlyList<string> Run(AcpiTable? firmware, string? vendor, bool disks) =>
    [
        .. firmware?.FanMap() ?? [],
        .. vendor is null ? [] : Try("funciones del fabricante", () => Classes(vendor)),
        .. disks ? Try("discos", Disks) : [],
    ];

    private static List<string> Classes(string vendor)
    {
        // Solo letras: el nombre viene del BIOS y va dentro de la consulta.
        var prefix = new string([.. vendor.TakeWhile(char.IsAsciiLetter)]);
        var filter = "__CLASS LIKE '%Fan%'" + (prefix.Length > 1 ? $" OR __CLASS LIKE '{prefix}%'" : "");
        var names = Query(@"root\WMI", $"SELECT * FROM meta_class WHERE {filter}", c => c.ClassPath.ClassName)
            .Distinct().Order(StringComparer.Ordinal).ToArray();
        var lines = names.Take(MaximumClasses).Select(n => $"WMI: {n}{Methods(n)}").ToList();
        if (names.Length > MaximumClasses) lines.Add($"WMI: y {names.Length - MaximumClasses} más");
        foreach (var table in Tables.Intersect(names, StringComparer.OrdinalIgnoreCase))
            lines.AddRange(Try(table, () => Query(@"root\WMI", $"SELECT * FROM {table}", r => $"{table}: {Row(r)}")));
        if (names.Length == 0) lines.Add("WMI: el fabricante no publica funciones de ventilador");
        return lines;
    }

    /// <summary>Solo sus nombres. No se llama a ninguna.</summary>
    private static string Methods(string name)
    {
        try
        {
            using var definition = new ManagementClass(@"root\WMI", name, null);
            var methods = definition.Methods.Cast<MethodData>().Select(m => m.Name).ToArray();
            return methods.Length == 0 ? "" : $" ({string.Join(", ", methods)})";
        }
        catch (Exception e) when (Expected(e))
        {
            return "";
        }
    }

    private static List<string> Disks() =>
    [
        .. Query(@"root\CIMV2", "SELECT Model, InterfaceType FROM Win32_DiskDrive", d => $"Disco según Windows: {d["Model"]}, {d["InterfaceType"]}"),
        .. Query(@"root\CIMV2", "SELECT Name, Service FROM Win32_PnPEntity WHERE PNPClass = 'SCSIAdapter' OR PNPClass = 'HDC'",
            c => $"Controlador de disco: {c["Name"]}, {c["Service"]}"),
    ];

    private static string Row(ManagementBaseObject row) => string.Join(", ", row.Properties.Cast<PropertyData>()
        .Where(p => p.Name is not ("InstanceName" or "Active"))
        .Select(p => $"{p.Name} {(p.Value is Array values ? string.Join(" ", values.Cast<object>().Take(32)) : p.Value)}"));

    private static List<string> Query(string scope, string query, Func<ManagementBaseObject, string> text)
    {
        using var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(query),
            new System.Management.EnumerationOptions { Timeout = Timeout, ReturnImmediately = true });
        using var found = searcher.Get();
        var lines = new List<string>();
        foreach (var item in found.Cast<ManagementBaseObject>())
            using (item)
                lines.Add(text(item));
        return lines;
    }

    private static List<string> Try(string what, Func<List<string>> read)
    {
        try
        {
            return read();
        }
        catch (Exception e) when (Expected(e))
        {
            return [$"Sin respuesta de Windows sobre {what}: {e.GetType().Name}"];
        }
    }

    private static bool Expected(Exception e) => e is ManagementException or COMException or UnauthorizedAccessException;
}
