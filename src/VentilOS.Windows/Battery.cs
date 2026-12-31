using System.Management;
using System.Runtime.Versioning;
using VentilOS.Core.Laptops;

namespace VentilOS.Windows;

/// <summary>Capacidad y voltaje de la batería, con las clases de Windows. Solo consulta.</summary>
[SupportedOSPlatform("windows")]
internal static class Battery
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <returns>Null si no hay exactamente una batería o Windows no contesta.</returns>
    public static BatteryFacts? Read()
    {
        try
        {
            return Only("BatteryFullChargedCapacity", "FullChargedCapacity") is { } charge && Only("BatteryStatus", "Voltage") is { } voltage
                ? new BatteryFacts(charge, voltage) : null;
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static double? Only(string type, string property)
    {
        using var searcher = new ManagementObjectSearcher(new ManagementScope(@"root\WMI"), new ObjectQuery($"SELECT {property} FROM {type}"),
            new System.Management.EnumerationOptions { Timeout = Timeout, ReturnImmediately = true });
        using var found = searcher.Get();
        var values = new List<double>();
        foreach (var item in found.Cast<ManagementObject>())
            using (item)
                values.Add(Convert.ToDouble(item[property] ?? 0, System.Globalization.CultureInfo.InvariantCulture));
        return values is [var only] ? only : null;
    }
}
