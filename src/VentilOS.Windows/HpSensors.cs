using System.Management;
using System.Runtime.Versioning;
using VentilOS.Core.Hardware;

namespace VentilOS.Windows;

/// <summary>Una fila de HPBIOS_BIOSNumericSensor.</summary>
public sealed record HpRow(string Name, uint SensorType, uint Status, uint Units, int Modifier, uint Reading);

/// <summary>
/// Ventiladores y temperaturas que publican por WMI los equipos HP de línea empresarial. Solo consulta.
/// Clase y valores según la documentación del driver hp-wmi-sensors de Linux y el documento CMI de HP.
/// </summary>
public static class HpSensors
{
    private const string Query = "SELECT * FROM HPBIOS_BIOSNumericSensor";
    private static readonly string[] Namespaces = [@"root\HP\InstrumentedBIOS", @"root\WMI"];
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private const uint Temperature = 2, AirFlow = 12;
    private const uint Celsius = 2, Fahrenheit = 3, Kelvin = 4, Rpm = 19;

    /// <returns>Null si este equipo no publica estos datos.</returns>
    [SupportedOSPlatform("windows")]
    public static IReadOnlyList<HpRow>? Read()
    {
        foreach (var scope in Namespaces)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    new ManagementScope(scope), new ObjectQuery(Query), new System.Management.EnumerationOptions { Timeout = Timeout, ReturnImmediately = true });
                using var found = searcher.Get();
                var rows = new List<HpRow>();
                foreach (var item in found.Cast<ManagementObject>())
                    using (item)
                        rows.Add(new HpRow(item["Name"] as string ?? "", Number(item, "SensorType"), Number(item, "OperationalStatus"),
                            Number(item, "BaseUnits"), Convert.ToInt32(item["UnitModifier"] ?? 0), Number(item, "CurrentReading")));
                if (rows.Count > 0) return rows;
            }
            catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
            {
                // Lo normal en equipos de consumo: la clase no existe.
            }
        }

        return null;
    }

    public static IReadOnlyList<(FanDescriptor Fan, double? Rpm)> Fans(IReadOnlyList<HpRow> rows)
    {
        var fans = rows.Where(r => r is { SensorType: AirFlow, Units: Rpm }).ToArray();
        return [.. fans.Select((r, i) => (
            new FanDescriptor($"hp/fan/{i}", fans.Length == 1 ? "Ventilador" : Named(r, $"Ventilador {i + 1}"), FanKind.Fan,
                IsControllable: false, CanRestore: false, ReportsRpm: true, MinimumSafePercent: 0),
            Value(r) is { } rpm and >= 0 and < 20000 ? rpm : (double?)null))];
    }

    public static IReadOnlyList<(SensorDescriptor Sensor, double? Celsius)> Temperatures(IReadOnlyList<HpRow> rows) =>
    [.. rows.Where(r => r.SensorType == Temperature && r.Units is (Celsius or Fahrenheit or Kelvin))
        .Select((r, i) => (
            new SensorDescriptor($"hp/temperature/{i}", Named(r, $"Sensor {i + 1}"), SensorKind.Temperature, ComponentKind.Motherboard),
            Value(r) is not { } v ? (double?)null : r.Units switch
            {
                Fahrenheit => (v - 32) / 1.8,
                Kelvin => v - 273.15,
                _ => v,
            }))];

    /// <summary>Sin contacto, comunicación perdida, abortado o error: la lectura no es fiable.</summary>
    private static double? Value(HpRow row) =>
        row.Status is 6 or 7 or 12 or 13 or 14 || Math.Abs(row.Modifier) > 9 ? null : row.Reading * Math.Pow(10, row.Modifier);

    private static string Named(HpRow row, string fallback) => string.IsNullOrWhiteSpace(row.Name) ? fallback : row.Name.Trim();

    [SupportedOSPlatform("windows")]
    private static uint Number(ManagementBaseObject item, string property) => Convert.ToUInt32(item[property] ?? 0u);
}
