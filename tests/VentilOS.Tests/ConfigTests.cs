using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Simulator;

namespace VentilOS.Tests;

public sealed class ConfigTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ventilos-").FullName;
    private string File => Path.Combine(_folder, "config.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static AppConfig Sample => new()
    {
        CriticalTemperature = 85,
        MachineFingerprint = SimulatedMachine.Laptop.Identity.Fingerprint,
        ControlledFans = ["cpu.fan"],
        FanNames = new Dictionary<string, string> { ["cpu.fan"] = "Principal" },
        CustomProfiles =
        [
            new("noche", "Noche", new Dictionary<string, FanSetting>
            {
                ["cpu.fan"] = new CurveSetting(new FanCurve([new(40, 20), new(80, 100)]),
                    new SensorMix(MixMode.Weighted, [new("cpu.package", 2), new("disk")]), 4, 12, 3),
                ["case.fan"] = new FixedSetting(35),
                ["pump"] = AutomaticSetting.Instance,
            }),
        ],
    };

    [Fact]
    public void Everything_survives_saving_and_loading()
    {
        var store = new ConfigStore(File);
        Assert.Equal(ConfigLoadOutcome.FirstRun, store.Load().Outcome);
        store.Save(Sample);
        var (config, outcome) = store.Load();
        Assert.Equal(ConfigLoadOutcome.Loaded, outcome);
        Assert.Equal(ConfigStore.Export(Sample), ConfigStore.Export(config));
        var curve = Assert.IsType<CurveSetting>(config.CustomProfiles[0].Fans["cpu.fan"]);
        Assert.Equal((4, 12, 3), (curve.Hysteresis, curve.RampUp, curve.RampDown));
        Assert.Equal(2, curve.Source.Inputs[0].Weight);
    }

    [Fact]
    public void Corrupt_file_is_recovered_from_backup_and_kept_for_review()
    {
        var store = new ConfigStore(File);
        store.Save(Sample);
        store.Save(Sample with { CriticalTemperature = 80 });
        System.IO.File.WriteAllText(File, "{ \"schemaVersion\": 1, \"crit");
        var (config, outcome) = store.Load();
        Assert.Equal(ConfigLoadOutcome.RecoveredFromBackup, outcome);
        Assert.Equal(85, config.CriticalTemperature);
        Assert.True(System.IO.File.Exists(File + ".corrupt"));
        Assert.Equal(ConfigLoadOutcome.Loaded, store.Load().Outcome);
    }

    [Fact]
    public void Without_a_valid_backup_defaults_give_no_permissions()
    {
        System.IO.File.WriteAllText(File, "basura");
        System.IO.File.WriteAllText(File + ".bak", "");
        var (config, outcome) = new ConfigStore(File).Load();
        Assert.Equal(ConfigLoadOutcome.ResetToDefaults, outcome);
        Assert.Empty(config.ControlledFans);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{\"schemaVersion\":99}")]
    [InlineData("{\"controlledFans\":null}")]
    [InlineData("{\"customProfiles\":[{\"id\":\"a\",\"name\":\"a\"}]}")]
    [InlineData("{\"customProfiles\":[{\"id\":\"a\",\"name\":\"a\",\"fans\":{\"f\":{\"mode\":\"fixed\",\"percent\":900}}}]}")]
    [InlineData("{\"customProfiles\":[{\"id\":\"a\",\"name\":\"a\",\"fans\":{\"f\":{\"mode\":\"registro\"}}}]}")]
    [InlineData("{\"customProfiles\":[{\"id\":\"a\",\"name\":\"a\",\"fans\":{\"f\":{\"mode\":\"curve\"}}}]}")]
    public void Invalid_imports_are_rejected(string text) =>
        Assert.Throws<InvalidDataException>(() => ConfigStore.Import(text));

    [Fact]
    public void Importing_on_another_machine_removes_permissions_but_keeps_profiles()
    {
        Assert.Equal(["cpu.fan"], Sample.ForMachine(SimulatedMachine.Laptop.Identity).ControlledFans);
        var moved = Sample.ForMachine(SimulatedMachine.Desktop.Identity);
        Assert.Empty(moved.ControlledFans);
        Assert.Single(moved.CustomProfiles);
    }
}
