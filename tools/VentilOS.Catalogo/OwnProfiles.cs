using System.Reflection;
using VentilOS.Core.Laptops;

namespace VentilOS.Catalogo;

/// <summary>Modelos que no están en NBFC-Linux y se agregaron comparando el firmware: docs/AGREGAR-UNA-LAPTOP.md</summary>
public static class OwnProfiles
{
    public static LaptopCatalog AddTo(LaptopCatalog catalog)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("propios.json")!;
        using var reader = new StreamReader(stream);
        var own = LaptopCatalog.Read(reader.ReadToEnd()).Profiles;
        if (own.FirstOrDefault(p => p.Firmware is null) is { } blind) throw new InvalidDataException($"{blind.Model} no dice qué firmware se comparó.");
        // Si el origen ya trae el modelo exacto, manda el suyo.
        var added = own.Where(p => p.Firmware is not null && catalog.Profiles.All(c => c.Model != p.Model || c.Firmware is not null)).ToArray();
        return catalog with
        {
            // El mismo orden que los archivos de origen, para que los cambios se puedan revisar.
            Profiles = [.. catalog.Profiles.Where(c => added.All(p => p.Model != c.Model)).Concat(added).OrderBy(p => p.Model + ".json", StringComparer.Ordinal)],
        };
    }
}
