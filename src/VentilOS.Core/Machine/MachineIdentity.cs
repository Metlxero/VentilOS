using System.Security.Cryptography;
using System.Text;

namespace VentilOS.Core.Machine;

public enum FormFactor { Unknown, Desktop, Laptop }

/// <summary>Datos que identifican el equipo. No incluye números de serie ni datos personales.</summary>
public sealed record MachineIdentity(
    string Manufacturer, string Model, string Board, string BiosVersion, FormFactor FormFactor)
{
    /// <summary>
    /// Cambia si cambia el equipo. El BIOS queda fuera para que actualizarlo no borre
    /// los permisos sin aviso: ese caso se compara aparte.
    /// </summary>
    public string Fingerprint => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('\n', Vendors.Normalize(Manufacturer), ModelName.Normalize(Model), ModelName.Normalize(Board)))))[..16];
}

/// <summary>Obtiene la identidad del equipo. En Windows leerá SMBIOS mediante WMI.</summary>
public interface IMachineIdentitySource
{
    MachineIdentity Detect();
}

public static class ModelName
{
    /// <summary>Iguala mayúsculas y espacios. No quita palabras: "dv6" y "dv6 6190" son equipos distintos.</summary>
    public static string Normalize(string? value) => string.Join(' ',
        (value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
}

public static class Vendors
{
    private static readonly (string Prefix, string Name)[] Known =
    [
        ("ASUS", "ASUS"), ("DELL", "DELL"), ("MICRO-STAR", "MSI"), ("ACER", "ACER"), ("LENOVO", "LENOVO"), ("SONY", "SONY"), ("TOSHIBA", "TOSHIBA"),
        ("FUJITSU", "FUJITSU"), ("GIGABYTE", "GIGABYTE"), ("MEDION", "MEDION"), ("PACKARD BELL", "PACKARD BELL"), ("GATEWAY", "GATEWAY"), ("TIMI", "XIAOMI"),
    ];

    public static string Normalize(string? value)
    {
        var name = ModelName.Normalize(value);
        if (name is "HEWLETT-PACKARD" or "HP INC." or "HP") return "HP";
        // El BIOS añade la razón social: "ASUSTeK COMPUTER INC.", "Dell Inc.", "Micro-Star International Co., Ltd.".
        return Known.FirstOrDefault(k => name.StartsWith(k.Prefix, StringComparison.Ordinal)).Name ?? name;
    }
}

public static class FormFactorDetector
{
    /// <summary>Usa los tipos de chasis de SMBIOS y, si no son claros, la presencia de batería.</summary>
    public static FormFactor Detect(IEnumerable<int> chassisTypes, bool hasBattery)
    {
        var types = chassisTypes.ToArray();
        if (types.Any(t => t is 8 or 9 or 10 or 14 or 30 or 31 or 32)) return FormFactor.Laptop;
        if (types.Any(t => t is 3 or 4 or 5 or 6 or 7 or 13 or 15 or 16 or 35 or 36)) return FormFactor.Desktop;
        return hasBattery ? FormFactor.Laptop : FormFactor.Unknown;
    }
}
