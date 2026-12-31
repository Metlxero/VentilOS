using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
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

    /// <summary>Solo una clase puede llamar a los métodos que cambian una velocidad.</summary>
    [Theory]
    [InlineData("VentilOS.Windows.dll", new[] { "BoardFans", "EcBus" })]
    [InlineData("VentilOS.Service.dll", new string[0])]
    public void Only_one_class_can_change_a_fan(string file, string[] expected)
    {
        using var image = new PEReader(File.OpenRead(Path.Combine(AppContext.BaseDirectory, file)));
        var metadata = image.GetMetadataReader();
        var forbidden = metadata.MemberReferences
            .Where(h => metadata.GetString(metadata.GetMemberReference(h).Name) is "SetSoftware" or "SetDefault" or "WritePort")
            .Select(h => MetadataTokens.GetToken(h)).ToArray();
        Assert.Equal(expected.Length > 0, forbidden.Length > 0);
        var callers = new SortedSet<string>();
        foreach (var handle in metadata.MethodDefinitions)
        {
            var method = metadata.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0) continue;
            var code = image.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
            // call, callvirt y ldftn llevan detrás el identificador del método.
            for (var i = 0; i + 4 < code.Length; i++)
                if (code[i] is 0x28 or 0x6F or 0x06 or 0x07 && forbidden.Contains(BitConverter.ToInt32(code, i + 1)))
                {
                    var type = metadata.GetTypeDefinition(method.GetDeclaringType());
                    while (!type.GetDeclaringType().IsNil) type = metadata.GetTypeDefinition(type.GetDeclaringType());
                    callers.Add(metadata.GetString(type.Name));
                }
        }

        Assert.Equal(expected, callers);
    }

    [Fact]
    public void Fan_is_paired_with_its_own_control()
    {
        var fan = Raw(DeviceKind.Board, "CPU Fan", ReadingKind.Fan, index: 1);
        RawSensor byName = Raw(DeviceKind.Board, "CPU Fan", ReadingKind.Control, index: 0), byIndex = Raw(DeviceKind.Board, "Fan #2", ReadingKind.Control, index: 1);
        Assert.Equal(byName, SensorMap.ControlFor(fan, [fan, byIndex, byName]));
        Assert.Equal(byIndex, SensorMap.ControlFor(fan, [fan, byIndex]));
        Assert.Null(SensorMap.ControlFor(fan, [fan, byName with { HardwareId = "otra" }]));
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
