namespace VentilOS.Core.Machine;

public enum ProfileTrust { Untested, Community, Verified }

/// <param name="CanRestore">El perfil indica cómo devolver el control al firmware en todos sus ventiladores.</param>
/// <param name="NeedsReview">El importador encontró datos contradictorios.</param>
public sealed record CatalogEntry(
    string Model, string Author, string Source, ProfileTrust Trust, bool CanRestore, bool NeedsReview = false);

public enum SupportLevel
{
    /// <summary>Se puede ofrecer control, siempre con consentimiento y prueba previa.</summary>
    ControlAvailable,
    /// <summary>Solo temperaturas y RPM.</summary>
    ReadOnly,
}

public enum SupportReason
{
    DesktopController, VendorMethod, ExactProfile,
    ModelNotInCatalog, ModelUnknown, ProfileWithoutRestore, ProfileNeedsReview, AmbiguousProfile, NoDesktopController,
    /// <summary>Hay perfil, pero lo que se lee del chip no encaja con él.</summary>
    ProfileNotConfirmed,
    /// <summary>Hay perfil, pero sin PawnIO no se puede usar.</summary>
    DriverMissing,
}

/// <param name="SimilarModels">Solo informativo: un perfil parecido nunca se activa.</param>
public sealed record SupportReport(
    MachineIdentity Machine, SupportLevel Level, SupportReason Reason,
    CatalogEntry? Profile, IReadOnlyList<string> SimilarModels);

/// <summary>
/// Reconoce el equipo y dice qué se puede hacer en él. Lo usan el instalador,
/// el primer arranque y cada inicio del servicio, para que siempre den la misma respuesta.
/// </summary>
public sealed class ModelCatalog(IEnumerable<CatalogEntry> entries)
{
    // Modelos que los fabricantes dejan sin rellenar en el BIOS.
    private static readonly HashSet<string> Placeholders =
    [
        "", "SYSTEM PRODUCT NAME", "TO BE FILLED BY O.E.M.", "DEFAULT STRING", "NOT APPLICABLE", "NONE", "O.E.M.",
    ];

    private readonly ILookup<string, CatalogEntry> _entries = entries.ToLookup(e => ModelName.Normalize(e.Model));

    /// <param name="hasDesktopController">La placa expone al menos un ventilador controlable.</param>
    /// <param name="hasVendorMethod">Se comprobó en este equipo un método propio del fabricante.</param>
    public SupportReport Evaluate(MachineIdentity machine, bool hasDesktopController = false, bool hasVendorMethod = false)
    {
        SupportReport Report(SupportLevel level, SupportReason reason, CatalogEntry? profile = null, IReadOnlyList<string>? similar = null) =>
            new(machine, level, reason, profile, similar ?? []);

        if (hasVendorMethod) return Report(SupportLevel.ControlAvailable, SupportReason.VendorMethod);
        if (machine.FormFactor == FormFactor.Desktop)
            return hasDesktopController
                ? Report(SupportLevel.ControlAvailable, SupportReason.DesktopController)
                : Report(SupportLevel.ReadOnly, SupportReason.NoDesktopController);

        var model = ModelName.Normalize(machine.Model);
        if (Placeholders.Contains(model)) return Report(SupportLevel.ReadOnly, SupportReason.ModelUnknown);

        // Algunos BIOS omiten la marca en el modelo y el catálogo la incluye.
        var withVendor = $"{Vendors.Normalize(machine.Manufacturer)} {model}";
        var matches = _entries[model].Concat(model == withVendor ? [] : _entries[withVendor]).ToArray();

        return matches switch
        {
            [] => Report(SupportLevel.ReadOnly, SupportReason.ModelNotInCatalog, similar: FindSimilar(model, withVendor)),
            [{ NeedsReview: true } p] => Report(SupportLevel.ReadOnly, SupportReason.ProfileNeedsReview, p),
            [{ CanRestore: false } p] => Report(SupportLevel.ReadOnly, SupportReason.ProfileWithoutRestore, p),
            [var p] => Report(SupportLevel.ControlAvailable, SupportReason.ExactProfile, p),
            _ => Report(SupportLevel.ReadOnly, SupportReason.AmbiguousProfile, similar: [.. matches.Select(m => m.Model)]),
        };
    }

    private string[] FindSimilar(string model, string withVendor)
    {
        var words = withVendor.Split(' ').Concat(model.Split(' ')).ToHashSet();
        return [.. _entries
            .Select(g => (g.First().Model, Words: g.Key.Split(' ')))
            // Comparten marca y familia, por ejemplo "HP PROBOOK".
            .Where(e => e.Words.Length > 1 && words.Contains(e.Words[0]) && words.Contains(e.Words[1]))
            .OrderByDescending(e => e.Words.Count(words.Contains))
            .ThenBy(e => e.Model, StringComparer.Ordinal)
            .Take(3).Select(e => e.Model)];
    }
}
