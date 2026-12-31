using System.Security.Cryptography;
using System.Text;
using VentilOS.Catalogo;
using VentilOS.Core.Laptops;
using VentilOS.Core.Machine;

namespace VentilOS.Tests;

public class LaptopTests
{
    /// <summary>Un chip de mentira que habla el protocolo de ACPI y anota cada escritura.</summary>
    private sealed class FakeChip : IEcPorts
    {
        public readonly byte[] Registers = new byte[256];
        public readonly List<(byte Register, byte Value)> Writes = [];
        public bool Dead;
        public int Busy;
        private byte _command, _register, _output;
        private int _step;
        private bool _full;

        public byte ReadPort(byte port)
        {
            // Sin driver, la librería devuelve ceros.
            if (Dead) return 0;
            if (port == 0x66) return (byte)((_full ? 1 : 0) | (Busy-- > 0 ? 2 : 0));
            _full = false;
            return _output;
        }

        public void WritePort(byte port, byte value)
        {
            if (Dead) return;
            Assert.True(Busy <= 0, "Se escribió con el chip ocupado.");
            Busy = 3;
            if (port == 0x66)
            {
                (_command, _step) = (value, 0);
                return;
            }

            Assert.Equal(0x62, port);
            if (_step++ == 0)
            {
                _register = value;
                if (_command == 0x80) (_output, _full) = (Registers[value], true);
                return;
            }

            Assert.Equal(0x81, _command);
            Registers[_register] = value;
            Writes.Add((_register, value));
        }
    }

    private static readonly LaptopCatalog Catalog = LaptopCatalog.BuiltIn;
    private static LaptopProfile Profile(string model) => Catalog.Profiles.Single(p => p.Model == model);

    public static TheoryData<string> Usable => [.. Catalog.Profiles.Where(p => p is { CanRestore: true, NeedsReview: false }).Select(p => p.Model)];

    /// <summary>Con cada perfil utilizable: solo se tocan sus registros, y al soltar queda todo como dice el perfil.</summary>
    [Theory]
    [MemberData(nameof(Usable))]
    public void Every_usable_profile_only_touches_its_registers_and_undoes_them(string model)
    {
        var profile = Profile(model);
        var chip = new FakeChip();
        new Random(7).NextBytes(chip.Registers);
        var before = chip.Registers.ToArray();
        var fans = new EcFans(profile, new EmbeddedController(chip));
        var now = DateTimeOffset.UnixEpoch.AddYears(50);
        foreach (var percent in new[] { 100d, 25, 60 })
            for (var i = 0; i < profile.Fans.Count; i++)
            {
                fans.Set(EcFans.IdOf(i), percent);
                fans.Poll(now = now.AddSeconds(10));
            }

        for (var i = 0; i < profile.Fans.Count; i++) fans.Restore(EcFans.IdOf(i));
        Assert.All(chip.Writes, w => Assert.Contains(w.Register, profile.Writable));
        for (var r = 0; r < 256; r++)
            if (!profile.Writable.Contains((byte)r)) Assert.Equal(before[r], chip.Registers[r]);
        foreach (var write in profile.Writes.Where(w => w.Reset is not null).GroupBy(w => w.Register))
            if (profile.Fans.All(f => f.WriteRegister != write.Key)) Assert.Equal(write.Last().Reset, chip.Registers[write.Key]);
        foreach (var fan in profile.Fans.Where(f => f.Reset is not null).GroupBy(f => f.WriteRegister))
            Assert.Equal((byte)fan.Last().Reset!, chip.Registers[fan.Key]);
    }

    [Fact]
    public void Hp_8560p_writes_exactly_what_its_profile_says()
    {
        var chip = new FakeChip();
        var fans = new EcFans(Profile("HP EliteBook 8560p"), new EmbeddedController(chip));
        fans.Set(EcFans.IdOf(0), 50);
        Assert.Equal([(34, 1), (38, 28), (47, 68)], chip.Writes);
        chip.Writes.Clear();
        fans.Set(EcFans.IdOf(0), 100);
        Assert.Equal([(47, 48)], chip.Writes);
        chip.Writes.Clear();
        fans.Restore(EcFans.IdOf(0));
        Assert.Equal([(34, 1), (38, 0), (47, 255)], chip.Writes);
    }

    [Fact]
    public void Probook_4430s_reads_rpm_without_writing_and_uses_the_values_shown()
    {
        var profile = Profile("HP ProBook 4430s");
        var chip = new FakeChip();
        var fans = new EcFans(profile, new EmbeddedController(chip));
        // En automático puede girar más despacio que el mínimo del perfil: es normal y no lo descarta.
        chip.Registers[46] = 128;
        Assert.True(fans.LooksRight());
        fans.Poll(DateTimeOffset.UnixEpoch.AddYears(50));
        Assert.Equal(1920, fans.RpmOf(0));
        Assert.Null(fans.PercentOf(0));
        Assert.Empty(chip.Writes);

        fans.Set(EcFans.IdOf(0), 100);
        Assert.Equal([(34, 1), (38, 28), (47, 48)], chip.Writes);
        chip.Writes.Clear();
        fans.Restore(EcFans.IdOf(0));
        Assert.Equal([(34, 1), (38, 0), (47, 255)], chip.Writes);
    }

    [Theory]
    [InlineData(48, 5120d)]
    [InlineData(88, 2793d)]
    [InlineData(255, 0d)]
    [InlineData(0, null)]
    public void Rpm_uses_the_formula_in_the_firmware(int value, double? rpm) => Assert.Equal(rpm, Profile("HP ProBook 4430s").Fans[0].ToRpm(value));

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    public void Impossible_speed_means_the_profile_does_not_fit(byte value)
    {
        var chip = new FakeChip();
        chip.Registers[46] = value;
        Assert.False(new EcFans(Profile("HP ProBook 4430s"), new EmbeddedController(chip)).LooksRight());
    }

    [Fact]
    public void Only_compared_models_are_added_to_the_original_catalog()
    {
        var own = Assert.Single(Catalog.Profiles, p => p.Firmware is not null);
        Assert.Equal("HP ProBook 4430s", own.Model);
        var sibling = Profile("HP ProBook 4530s");
        Assert.Equal(sibling.Writes, own.Writes);
        Assert.Equal((sibling.Fans[0].WriteRegister, sibling.Fans[0].Slowest, sibling.Fans[0].Fastest, sibling.Fans[0].Reset),
            (own.Fans[0].WriteRegister, own.Fans[0].Slowest, own.Fans[0].Fastest, own.Fans[0].Reset));
        // Lo que se comparó en el firmware es lo que se usa.
        Assert.Equal(own.Fans[0].ReadRegister, own.Firmware!["FRDC"]);
        Assert.Equal(own.Fans[0].WriteRegister, own.Firmware["FTGC"]);
        Assert.Equal(own.Writes.Select(w => w.Register), [own.Firmware["CRZN"], own.Firmware["TEMP"]]);
        Assert.Equal(Catalog.Write(), OwnProfiles.AddTo(Catalog).Write());
        // Solo cuenta como probado lo que alguien probó.
        Assert.Equal(ProfileTrust.Verified, own.ToEntry("").Trust);
        Assert.All(Catalog.Profiles.Where(p => p.Tested is null), p => Assert.Equal(ProfileTrust.Community, p.ToEntry("").Trust));
    }

    [Fact]
    public void Uncommanded_fan_goes_to_full_speed_while_another_is_controlled()
    {
        var profile = Catalog.Profiles.First(p => p is { CanRestore: true, NeedsReview: false, Fans.Count: 2 } && p.Fans[0].WriteRegister != p.Fans[1].WriteRegister);
        var chip = new FakeChip();
        var fans = new EcFans(profile, new EmbeddedController(chip));
        fans.Set(EcFans.IdOf(0), 50);
        Assert.Equal((byte)profile.Fans[1].ToValue(100), chip.Registers[profile.Fans[1].WriteRegister]);
        fans.Set(EcFans.IdOf(1), 40);
        fans.Restore(EcFans.IdOf(0));
        Assert.Equal((byte)profile.Fans[0].ToValue(100), chip.Registers[profile.Fans[0].WriteRegister]);
    }

    [Fact]
    public void Control_is_taken_again_if_the_chip_drops_it()
    {
        var chip = new FakeChip();
        chip.Registers[46] = 68;
        var fans = new EcFans(Profile("HP EliteBook 8560p"), new EmbeddedController(chip));
        var now = DateTimeOffset.UnixEpoch.AddYears(50);
        fans.Set(EcFans.IdOf(0), 50);
        fans.Poll(now);
        Assert.Equal(50, fans.PercentOf(0));
        chip.Writes.Clear();
        chip.Registers[46] = 88;
        fans.Poll(now.AddSeconds(5));
        Assert.Equal([(34, 1), (38, 28), (47, 68)], chip.Writes);
    }

    [Fact]
    public void Profile_that_does_not_fit_or_a_missing_driver_means_no_control()
    {
        var chip = new FakeChip();
        var fans = new EcFans(Profile("HP EliteBook 8560p"), new EmbeddedController(chip));
        chip.Registers[46] = 12;
        Assert.False(fans.LooksRight());
        chip.Registers[46] = 60;
        Assert.True(fans.LooksRight());
        chip.Dead = true;
        Assert.Throws<IOException>(() => fans.LooksRight());
        Assert.Empty(chip.Writes);
    }

    [Theory]
    [InlineData("HP ProBook 450 G2", "HP ProBook 450 G1", false)]
    [InlineData("Acer Aspire 7551G", "Aspire S3", false)]
    [InlineData("Gigabyte Aero16", "Gigabyte", false)]
    [InlineData("Asus Zenbook UX31A", "UX31A", true)]
    [InlineData("Lenovo ThinkPad T490", "LENOVO 20N2CTO1WW", true)]
    [InlineData("HP Pavilion dv6", "HP Pavilion dv6 Notebook PC", true)]
    public void Copied_profiles_are_set_aside(string file, string declared, bool agrees) => Assert.Equal(agrees, Importer.Agrees(file, declared));

    [Theory]
    [InlineData("Hewlett-Packard", "HP ProBook 4530s", SupportReason.ExactProfile)]
    [InlineData("Hewlett-Packard", "HP ProBook 4430s", SupportReason.ExactProfile)]
    [InlineData("Hewlett-Packard", "HP ProBook 4330s", SupportReason.ModelNotInCatalog)]
    [InlineData("ASUSTeK COMPUTER INC.", "UX31A", SupportReason.ExactProfile)]
    [InlineData("LENOVO", "ThinkPad T490", SupportReason.ExactProfile)]
    [InlineData("Acer", "AOA110", SupportReason.ExactProfile)]
    [InlineData("Hewlett-Packard", "HP ProBook 450 G2", SupportReason.ProfileNeedsReview)]
    [InlineData("Hewlett-Packard", "UX31A", SupportReason.ModelNotInCatalog)]
    [InlineData("Hewlett-Packard", "HP Pavilion g6 Notebook PC", SupportReason.ModelNotInCatalog)]
    public void Real_catalog_recognizes_exact_models(string vendor, string model, SupportReason reason)
    {
        var report = Catalog.ToModels().Evaluate(new(vendor, model, "", "", FormFactor.Laptop));
        Assert.Equal(reason, report.Reason);
        Assert.Equal(reason == SupportReason.ExactProfile, report.Level == SupportLevel.ControlAvailable);
    }

    [Fact]
    public void Every_write_is_explained_with_its_way_back()
    {
        foreach (var profile in Catalog.Profiles.Where(p => p is { CanRestore: true, NeedsReview: false }))
        {
            var method = profile.Describe(Catalog.Source);
            Assert.Equal(profile.Fans.Count + profile.Writes.Count, method.Writes.Count);
            Assert.All(method.Writes, w => Assert.DoesNotContain(new[] { w.Target, w.Values, w.Purpose, w.Restore }, string.IsNullOrWhiteSpace));
            Assert.False(string.IsNullOrWhiteSpace(method.Author));
        }
    }

    [Fact]
    public void Only_a_signed_and_newer_catalog_is_accepted()
    {
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var text = (Catalog with { Version = Catalog.Version + 1 }).Write();
        var signature = Convert.ToBase64String(stranger.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256));
        Assert.True(Signatures.IsValid(Encoding.UTF8.GetBytes(text), signature, Convert.ToBase64String(stranger.ExportSubjectPublicKeyInfo())));
        Assert.False(Signatures.IsValid(Encoding.UTF8.GetBytes(text), signature));
        Assert.False(Signatures.IsValid(Encoding.UTF8.GetBytes(text), "no es base64"));

        var folder = Directory.CreateTempSubdirectory("ventilos-cat-").FullName;
        try
        {
            var path = Path.Combine(folder, "laptops.json");
            var store = new CatalogStore(path);
            Assert.Null(store.Accept(text, signature, Catalog.Version));
            Assert.False(File.Exists(path));
            // Un archivo puesto a mano tampoco vale.
            File.WriteAllText(path, text);
            File.WriteAllText(path + ".sig", signature);
            Assert.Equal(Catalog.Version, store.Load().Version);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Catalog_survives_writing_and_reading()
    {
        Assert.Equal(Catalog.Write(), LaptopCatalog.Read(Catalog.Write()).Write());
        Assert.Throws<InvalidDataException>(() => LaptopCatalog.Read("{}"));
        Assert.Throws<InvalidDataException>(() => LaptopCatalog.Read(Catalog.Write().Replace("\"slowest\":88", "\"slowest\":900")));
    }
}
