using VentilOS.Core.Configuration;

namespace VentilOS.Core.Laptops;

/// <summary>Último catálogo descargado. Se vuelve a comprobar su firma cada vez que se abre.</summary>
public sealed class CatalogStore(string path)
{
    private string SignaturePath => path + ".sig";

    public LaptopCatalog Load()
    {
        var builtIn = LaptopCatalog.BuiltIn;
        try
        {
            var saved = LaptopCatalog.ReadSigned(File.ReadAllText(path), File.ReadAllText(SignaturePath));
            return saved.Version > builtIn.Version ? saved : builtIn;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return builtIn;
        }
    }

    /// <returns>El catálogo nuevo, o null si no es válido o no es más reciente.</returns>
    public LaptopCatalog? Accept(string text, string signature, int currentVersion)
    {
        try
        {
            var catalog = LaptopCatalog.ReadSigned(text, signature);
            if (catalog.Version <= currentVersion) return null;
            ConfigStore.WriteSafely(path, text);
            ConfigStore.WriteSafely(SignaturePath, signature);
            return catalog;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
