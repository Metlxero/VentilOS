using System.Management;
using Microsoft.Win32;
using System.Runtime.Versioning;
using VentilOS.Core.Machine;

namespace VentilOS.Windows;

/// <summary>Reconoce el equipo con los datos que el fabricante guarda en el BIOS. No lee números de serie.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsMachine : IMachineIdentitySource
{
    public MachineIdentity Detect()
    {
        var system = First("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
        var board = First("SELECT Product FROM Win32_BaseBoard");
        var bios = First("SELECT SMBIOSBIOSVersion FROM Win32_BIOS");
        var chassis = First("SELECT ChassisTypes FROM Win32_SystemEnclosure")?["ChassisTypes"] as ushort[] ?? [];
        var (vendor, model) = (Text(system, "Manufacturer"), Text(system, "Model"));
        // Lenovo guarda en el modelo un código, como 20N2CTO1WW, y el nombre comercial en la versión.
        if (Vendors.Normalize(vendor) == "LENOVO" && Text(First("SELECT Version FROM Win32_ComputerSystemProduct"), "Version") is var name && name.Contains(' '))
            model = name;
        return new MachineIdentity(
            vendor, model, Text(board, "Product"), Text(bios, "SMBIOSBIOSVersion"),
            FormFactorDetector.Detect(chassis.Select(c => (int)c), First("SELECT Name FROM Win32_Battery") is not null));
    }

    /// <summary>Versión de PawnIO instalada, o null. Es la misma clave que consulta LibreHardwareMonitor.</summary>
    public static string? DriverVersion()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
        return key?.GetValue("DisplayVersion") as string;
    }

    private static ManagementBaseObject? First(string query)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            using var found = searcher.Get();
            return found.Cast<ManagementBaseObject>().FirstOrDefault();
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static string Text(ManagementBaseObject? item, string property) => (item?[property] as string)?.Trim() ?? "";
}
