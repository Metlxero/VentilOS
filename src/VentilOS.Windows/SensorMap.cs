using System.Text.RegularExpressions;
using VentilOS.Core.Hardware;

namespace VentilOS.Windows;

public enum DeviceKind { Other, Cpu, Gpu, Memory, Storage, Board }

public enum ReadingKind { Other, Temperature, Load, Fan, Control }

/// <summary>
/// Un sensor tal como lo entrega LibreHardwareMonitor, sin usar sus tipos: así estas reglas se
/// pueden probar fuera de Windows.
/// </summary>
public sealed record RawSensor(DeviceKind Device, string HardwareId, string HardwareName, ReadingKind Kind, int Index, string Name, string Id);

/// <summary>
/// Elige qué sensores se muestran y con qué nombre. Es una lista de permitidos: la librería entrega como
/// temperatura cosas que no lo son, como los límites de fábrica de discos y RAM o la distancia al máximo del procesador.
/// </summary>
public static partial class SensorMap
{
    // El orden decide cuál representa al procesador cuando hay varios.
    private static readonly string[] CpuMain = ["CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "CPU Cores", "Core Max"];

    private static readonly Dictionary<string, string> GpuNames = new()
    {
        ["GPU Core"] = "", ["GPU"] = "", ["GPU Hot Spot"] = ", punto más caliente",
        ["GPU Memory"] = ", memoria", ["GPU Memory Junction"] = ", memoria",
    };

    public static IReadOnlyList<(RawSensor Raw, SensorDescriptor Sensor)> Sensors(IReadOnlyCollection<RawSensor> raw)
    {
        var result = new List<(RawSensor, SensorDescriptor)>();
        foreach (var hardware in raw.GroupBy(s => s.HardwareId))
        {
            var temperatures = hardware.Where(s => s.Kind == ReadingKind.Temperature).ToArray();
            var type = hardware.First().Device;
            result.AddRange(type switch
            {
                DeviceKind.Cpu => Cpu(temperatures),
                DeviceKind.Gpu => Gpu(temperatures, SeveralOf(raw, DeviceKind.Gpu)),
                DeviceKind.Storage => Storage(temperatures, SeveralOf(raw, DeviceKind.Storage)),
                DeviceKind.Memory => Memory(temperatures),
                DeviceKind.Board => temperatures.Select(s =>
                    (s, new SensorDescriptor(s.Id, s.Name, SensorKind.Temperature, ComponentKind.Motherboard))),
                _ => [],
            });

            var (component, load) = type == DeviceKind.Cpu ? (ComponentKind.Cpu, "CPU Total") : (ComponentKind.Gpu, "GPU Core");
            if (type is DeviceKind.Cpu or DeviceKind.Gpu)
                result.AddRange(hardware.Where(s => s.Kind == ReadingKind.Load && s.Name == load).Take(1)
                    .Select(s => (s, new SensorDescriptor(s.Id, "Uso", SensorKind.Load, component, IsPrimary: true))));
        }

        return result;
    }

    /// <summary>
    /// Mando que mueve un ventilador: el del mismo nombre o, si no hay, el del mismo número. La librería no
    /// garantiza la pareja, y por eso cada ventilador de placa se comprueba antes de poder bajarlo.
    /// </summary>
    public static RawSensor? ControlFor(RawSensor fan, IEnumerable<RawSensor> raw)
    {
        var controls = raw.Where(r => r.Kind == ReadingKind.Control && r.HardwareId == fan.HardwareId).ToArray();
        return controls.FirstOrDefault(c => c.Name == fan.Name) ?? controls.FirstOrDefault(c => c.Index == fan.Index);
    }

    private static IEnumerable<(RawSensor, SensorDescriptor)> Cpu(RawSensor[] sensors)
    {
        var main = CpuMain.Select(name => sensors.FirstOrDefault(s => s.Name == name)).FirstOrDefault(s => s is not null);
        if (main is not null)
            yield return (main, new SensorDescriptor(main.Id, "Procesador", SensorKind.Temperature, ComponentKind.Cpu, IsPrimary: true));

        var cores = sensors.Select(s => (Sensor: s, Match: CoreName().Match(s.Name))).Where(c => c.Match.Success).ToArray();
        for (var i = 0; i < cores.Length; i++)
        {
            var kind = cores[i].Match.Groups["kind"].Value;
            var name = $"Procesador, núcleo {(kind == "CPU" ? "" : kind)}{cores[i].Match.Groups["number"].Value}";
            yield return (cores[i].Sensor, new SensorDescriptor(cores[i].Sensor.Id, name, SensorKind.Temperature,
                ComponentKind.Cpu, IsPrimary: main is null && i == 0));
        }
    }

    private static IEnumerable<(RawSensor, SensorDescriptor)> Gpu(RawSensor[] sensors, bool several)
    {
        var name = several && sensors.Length > 0 ? sensors[0].HardwareName : "Tarjeta gráfica";
        return sensors.Where(s => GpuNames.ContainsKey(s.Name)).Select(s => (s, new SensorDescriptor(
            s.Id, name + GpuNames[s.Name], SensorKind.Temperature, ComponentKind.Gpu, IsPrimary: GpuNames[s.Name] == "")));
    }

    private static IEnumerable<(RawSensor, SensorDescriptor)> Storage(RawSensor[] sensors, bool several)
    {
        foreach (var s in sensors)
        {
            var name = several ? $"Disco {s.HardwareName}" : "Disco";
            if (s.Name is "Temperature" or "Composite Temperature")
                yield return (s, new SensorDescriptor(s.Id, name, SensorKind.Temperature, ComponentKind.Storage, IsPrimary: true));
            else if (NumberedTemperature().Match(s.Name) is { Success: true } extra)
                yield return (s, new SensorDescriptor(s.Id, $"{name}, sensor {extra.Groups[1].Value}", SensorKind.Temperature, ComponentKind.Storage));
        }
    }

    private static IEnumerable<(RawSensor, SensorDescriptor)> Memory(RawSensor[] sensors) => sensors
        .Where(s => DimmName().IsMatch(s.Name))
        .Select(s => (s, new SensorDescriptor(s.Id, $"Memoria RAM, módulo {int.Parse(DimmName().Match(s.Name).Groups[1].Value) + 1}",
            SensorKind.Temperature, ComponentKind.Memory, IsPrimary: true)));

    private static bool SeveralOf(IEnumerable<RawSensor> raw, DeviceKind kind) =>
        raw.Where(s => s.Device == kind).Select(s => s.HardwareId).Distinct().Skip(1).Any();

    // "CPU Core #1", "Core #1" y, en procesadores híbridos, "P-Core #1" o "E-Core #1".
    [GeneratedRegex(@"^(?:(?<kind>\w+)[ -])?Core #(?<number>\d+)$")]
    private static partial Regex CoreName();

    [GeneratedRegex(@"^Temperature #(\d+)$")]
    private static partial Regex NumberedTemperature();

    [GeneratedRegex(@"^DIMM #(\d{1,2})$")]
    private static partial Regex DimmName();
}
