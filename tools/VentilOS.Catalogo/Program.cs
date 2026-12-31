using System.Security.Cryptography;
using System.Text;
using VentilOS.Catalogo;
using VentilOS.Core.Laptops;

switch (args)
{
    case ["importar", var folder, var version, var source, var output]:
    {
        var (profiles, skipped) = Importer.Import(folder);
        var catalog = new LaptopCatalog(int.Parse(version), source, "GPL-3.0", profiles);
        File.WriteAllText(output, catalog.Write());
        _ = LaptopCatalog.Read(File.ReadAllText(output));
        Console.WriteLine($"{profiles.Count} perfiles. Se pueden usar {profiles.Count(p => p.CanRestore && !p.NeedsReview)}; "
            + $"{profiles.Count(p => p.NeedsReview)} por revisar y {profiles.Count(p => !p.CanRestore)} sin forma segura de deshacer.");
        foreach (var line in skipped) Console.WriteLine($"Fuera: {line}");
        return 0;
    }

    // La clave privada se guarda fuera del repositorio.
    case ["clave", var file]:
    {
        if (File.Exists(file)) throw new IOException("Ya existe una clave en ese archivo.");
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file, key.ExportPkcs8PrivateKeyPem());
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Console.WriteLine(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
        return 0;
    }

    case ["firmar", var file, var keyFile]:
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(File.ReadAllText(keyFile));
        var data = File.ReadAllBytes(file);
        var signature = Convert.ToBase64String(key.SignData(data, HashAlgorithmName.SHA256));
        if (!Signatures.IsValid(data, signature)) throw new CryptographicException("La clave no es la del proyecto.");
        File.WriteAllText(file + ".sig", signature + "\n", new UTF8Encoding(false));
        Console.WriteLine($"{file}.sig");
        return 0;
    }

    default:
        Console.Error.WriteLine("importar <carpeta share/nbfc> <AAAAMMDD> <origen> <salida> | clave <archivo> | firmar <archivo> <clave>");
        return 1;
}
