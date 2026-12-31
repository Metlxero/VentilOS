using System.Security.Cryptography;
using System.Text;
using VentilOS.Catalogo;
using VentilOS.Core.Laptops;
using VentilOS.Core.Updates;

switch (args)
{
    case ["importar", var folder, var version, var source, var output]:
    {
        var (profiles, skipped) = Importer.Import(folder);
        var catalog = OwnProfiles.AddTo(new LaptopCatalog(int.Parse(version), source, "GPL-3.0", profiles));
        File.WriteAllText(output, catalog.Write());
        _ = LaptopCatalog.Read(File.ReadAllText(output));
        Console.WriteLine($"{profiles.Count} perfiles. Se pueden usar {profiles.Count(p => p.CanRestore && !p.NeedsReview)}; "
            + $"{profiles.Count(p => p.NeedsReview)} por revisar y {profiles.Count(p => !p.CanRestore)} sin forma segura de deshacer.");
        foreach (var line in skipped) Console.WriteLine($"Fuera: {line}");
        return 0;
    }

    // Vuelve a poner los perfiles de propios.json sin importar NBFC-Linux otra vez.
    case ["propios", var version, var file]:
    {
        var catalog = OwnProfiles.AddTo(LaptopCatalog.Read(File.ReadAllText(file)) with { Version = int.Parse(version) });
        File.WriteAllText(file, catalog.Write());
        _ = LaptopCatalog.Read(File.ReadAllText(file));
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

    case ["manifiesto", var version, var installer, var output]:
    {
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(installer)));
        File.WriteAllText(output, new UpdateManifest(version, Path.GetFileName(installer), hash, LaptopCatalog.BuiltIn.Version).Write());
        return 0;
    }

    case ["pagina", var output]:
        File.WriteAllText(output, CompatibilityPage.Create(LaptopCatalog.BuiltIn));
        return 0;

    default:
        Console.Error.WriteLine("importar <carpeta share/nbfc> <AAAAMMDD> <origen> <salida> | propios <AAAAMMDD> <catálogo> | clave <archivo> | firmar <archivo> <clave> | manifiesto <versión> <instalador> <salida> | pagina <salida>");
        return 1;
}
