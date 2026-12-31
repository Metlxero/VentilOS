using VentilOS.Core.Machine;

namespace VentilOS.Tests;

public class MachineTests
{
    private static readonly ModelCatalog Catalog = new(
    [
        new("HP ProBook 4530s", "Autor", "prueba", ProfileTrust.Community, CanRestore: true),
        new("HP ProBook 6460b", "Autor", "prueba", ProfileTrust.Community, CanRestore: true, NeedsReview: true),
        new("HP Pavilion dv6 Notebook PC", "Autor", "prueba", ProfileTrust.Community, CanRestore: true),
        new("Acer Sin Restaurar", "Autor", "prueba", ProfileTrust.Community, CanRestore: false),
        new("Acer Repetida", "A", "prueba", ProfileTrust.Community, CanRestore: true),
        new("ACER REPETIDA", "B", "prueba", ProfileTrust.Community, CanRestore: true),
    ]);

    private static MachineIdentity Laptop(string model, string vendor = "Hewlett-Packard") =>
        new(vendor, model, "Placa", "F.01", FormFactor.Laptop);

    [Theory]
    [InlineData("HP ProBook 4530s")]
    [InlineData("  hp  probook 4530S ")]
    [InlineData("ProBook 4530s")]
    public void Exact_model_is_recognized(string model)
    {
        var report = Catalog.Evaluate(Laptop(model));
        Assert.Equal(SupportLevel.ControlAvailable, report.Level);
        Assert.Equal("HP ProBook 4530s", report.Profile!.Model);
    }

    [Theory]
    [InlineData("HP ProBook 4530")]
    [InlineData("HP ProBook 4530s Special")]
    public void Similar_model_is_only_mentioned(string model)
    {
        var report = Catalog.Evaluate(Laptop(model));
        Assert.Equal(SupportLevel.ReadOnly, report.Level);
        Assert.Equal(SupportReason.ModelNotInCatalog, report.Reason);
        Assert.Null(report.Profile);
        Assert.Contains("HP ProBook 4530s", report.SimilarModels);
        Assert.DoesNotContain("HP Pavilion dv6 Notebook PC", report.SimilarModels);
    }

    [Theory]
    [InlineData("HP ProBook 6460b", "HP", SupportReason.ProfileNeedsReview)]
    [InlineData("Acer Sin Restaurar", "Acer", SupportReason.ProfileWithoutRestore)]
    [InlineData("Acer Repetida", "Acer", SupportReason.AmbiguousProfile)]
    [InlineData("To Be Filled By O.E.M.", "", SupportReason.ModelUnknown)]
    [InlineData("", "HP", SupportReason.ModelUnknown)]
    public void Doubtful_cases_stay_read_only(string model, string vendor, SupportReason reason)
    {
        var report = Catalog.Evaluate(Laptop(model, vendor));
        Assert.Equal(SupportLevel.ReadOnly, report.Level);
        Assert.Equal(reason, report.Reason);
    }

    [Fact]
    public void Desktop_depends_on_its_controller_and_never_uses_laptop_profiles()
    {
        var desktop = Laptop("HP ProBook 4530s") with { FormFactor = FormFactor.Desktop };
        Assert.Equal(SupportReason.NoDesktopController, Catalog.Evaluate(desktop).Reason);
        Assert.Equal(SupportReason.DesktopController, Catalog.Evaluate(desktop, hasDesktopController: true).Reason);
    }

    [Fact]
    public void Vendor_method_has_priority() =>
        Assert.Equal(SupportReason.VendorMethod, Catalog.Evaluate(Laptop("HP ProBook 4530s"), hasVendorMethod: true).Reason);

    [Theory]
    [InlineData(new[] { 10 }, false, FormFactor.Laptop)]
    [InlineData(new[] { 3 }, true, FormFactor.Desktop)]
    [InlineData(new[] { 2 }, true, FormFactor.Laptop)]
    [InlineData(new int[0], false, FormFactor.Unknown)]
    public void Form_factor_is_detected(int[] chassis, bool battery, FormFactor expected) =>
        Assert.Equal(expected, FormFactorDetector.Detect(chassis, battery));

    [Fact]
    public void Fingerprint_ignores_vendor_spelling_and_bios_but_not_model()
    {
        var machine = Laptop("HP ProBook 4530s");
        Assert.Equal(machine.Fingerprint, (machine with { Manufacturer = "HP", BiosVersion = "F.60" }).Fingerprint);
        Assert.NotEqual(machine.Fingerprint, (machine with { Model = "HP ProBook 4540s" }).Fingerprint);
    }
}
