using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using VentilOS.Core.Hardware;
using VentilOS.Windows;

namespace VentilOS.Tests;

public class WindowsReadingTests
{
    private static RawSensor Raw(DeviceKind type, string name, ReadingKind kind = ReadingKind.Temperature, string hardware = "h", int index = 0) =>
        new(type, hardware, $"Modelo {hardware}", kind, index, name, $"/{type}/{hardware}/{kind}/{name}");

    private static SensorDescriptor[] Map(params RawSensor[] raw) => [.. SensorMap.Sensors(raw).Select(m => m.Sensor)];

    [Fact]
    public void Intel_processor_shows_package_and_cores_only()
    {
        // Lo que entrega la librería para un Core i5 de segunda generación.
        var sensors = Map(Raw(DeviceKind.Cpu, "Core Max"), Raw(DeviceKind.Cpu, "Core Average"), Raw(DeviceKind.Cpu, "CPU Core #1"),
            Raw(DeviceKind.Cpu, "CPU Core #2"), Raw(DeviceKind.Cpu, "CPU Package"), Raw(DeviceKind.Cpu, "CPU Core #1 Distance to TjMax"),
            Raw(DeviceKind.Cpu, "CPU Total", ReadingKind.Load), Raw(DeviceKind.Cpu, "CPU Core #1 Thread #1", ReadingKind.Load));
        Assert.Equal(["Procesador", "Procesador, núcleo 1", "Procesador, núcleo 2", "Uso"], sensors.Select(s => s.Name));
        Assert.Equal("Procesador", Assert.Single(sensors, s => s is { IsPrimary: true, Kind: SensorKind.Temperature }).Name);
    }

    [Theory]
    [InlineData("Core (Tctl/Tdie)")]
    [InlineData("CPU Cores")]
    [InlineData("CPU Core #1")]
    public void Every_processor_has_one_main_sensor(string name) =>
        Assert.Single(Map(Raw(DeviceKind.Cpu, name)), s => s.IsPrimary);

    [Fact]
    public void Factory_limits_are_not_temperatures()
    {
        Assert.Equal(["Disco", "Disco, sensor 1"], Map(Raw(DeviceKind.Storage, "Composite Temperature"), Raw(DeviceKind.Storage, "Temperature #1"),
            Raw(DeviceKind.Storage, "Warning Temperature"), Raw(DeviceKind.Storage, "Critical Temperature")).Select(s => s.Name));
        Assert.Equal(["Memoria RAM, módulo 1"], Map(Raw(DeviceKind.Memory, "DIMM #0"), Raw(DeviceKind.Memory, "Temperature Sensor Resolution"),
            Raw(DeviceKind.Memory, "Thermal Sensor High Limit"), Raw(DeviceKind.Memory, "Thermal Sensor Critical Limit")).Select(s => s.Name));
    }

    [Fact]
    public void Several_disks_are_told_apart() => Assert.Equal(["Disco Modelo a", "Disco Modelo b"],
        Map(Raw(DeviceKind.Storage, "Temperature", hardware: "a"), Raw(DeviceKind.Storage, "Temperature", hardware: "b")).Select(s => s.Name));

    [Fact]
    public void Hp_fans_and_temperatures_are_converted()
    {
        HpRow[] rows =
        [
            new("CPU Fan Speed", 12, 2, 19, 0, 2450), new("Lost Fan", 12, 13, 19, 0, 900), new("Flow", 12, 2, 18, 0, 5),
            new("CPU Thermal Index", 2, 2, 2, 0, 51), new("Ambient", 2, 2, 3, 0, 86), new("Tenths", 2, 2, 2, -1, 405), new("Voltage", 3, 2, 5, 0, 12),
        ];
        var fans = HpSensors.Fans(rows);
        Assert.Equal([2450d, null], fans.Select(f => f.Rpm));
        Assert.All(fans, f => Assert.False(f.Fan.IsControllable || f.Fan.CanRestore));
        Assert.Equal([51, 30, 40.5], HpSensors.Temperatures(rows).Select(t => Math.Round(t.Celsius!.Value, 1)));
    }

    /// <summary>El código que corre con privilegios no contiene ninguna llamada para cambiar un ventilador.</summary>
    [Theory]
    [InlineData("VentilOS.Windows.dll")]
    [InlineData("VentilOS.Service.dll")]
    public void Service_cannot_change_a_fan(string file)
    {
        using var image = new PEReader(File.OpenRead(Path.Combine(AppContext.BaseDirectory, file)));
        var metadata = image.GetMetadataReader();
        var members = metadata.MemberReferences.Select(h => metadata.GetString(metadata.GetMemberReference(h).Name)).ToArray();
        var types = metadata.TypeReferences.Select(h => metadata.GetString(metadata.GetTypeReference(h).Name)).ToArray();
        Assert.Contains("ToString", members);
        Assert.Empty(members.Intersect(["SetSoftware", "SetDefault", "get_Control", "SetFanPercent", "WriteSmBus", "Execute", "ExecuteHr"]));
        Assert.DoesNotContain("IControl", types);
        Assert.DoesNotContain("PawnIo", types);
    }

    /// <summary>Ninguna dependencia trae un driver propio dentro, en especial WinRing0.</summary>
    [Fact]
    public void No_dependency_carries_a_driver()
    {
        var files = Directory.GetFiles(AppContext.BaseDirectory, "*.dll", SearchOption.AllDirectories);
        Assert.Contains(files, f => f.EndsWith("LibreHardwareMonitorLib.dll"));
        Assert.Empty(Directory.GetFiles(AppContext.BaseDirectory, "*.sys", SearchOption.AllDirectories));
        foreach (var file in files)
        {
            using var image = new PEReader(File.OpenRead(file));
            if (!image.HasMetadata) continue;
            var metadata = image.GetMetadataReader();
            foreach (var handle in metadata.ManifestResources)
            {
                var name = metadata.GetString(metadata.GetManifestResource(handle).Name);
                Assert.False(name.Contains("WinRing", StringComparison.OrdinalIgnoreCase)
                             || name.EndsWith(".sys", StringComparison.OrdinalIgnoreCase), $"{file}: {name}");
            }
        }
    }
}
