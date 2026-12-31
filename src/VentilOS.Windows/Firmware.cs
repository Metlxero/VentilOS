using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using VentilOS.Core.Laptops;

namespace VentilOS.Windows;

/// <summary>Lee la copia de la tabla DSDT que Windows cargó al encender. Solo lectura y sin driver.</summary>
[SupportedOSPlatform("windows")]
public static class Firmware
{
    // 'ACPI' como proveedor, y 'DSDT' con los bytes en el orden en que están en la tabla.
    private const uint Provider = 0x41435049, Dsdt = 0x54445344;

    /// <returns>Null si Windows no la entrega.</returns>
    public static AcpiTable? ReadDsdt()
    {
        var size = GetSystemFirmwareTable(Provider, Dsdt, null, 0);
        if (size is 0 or > 16 * 1024 * 1024) return null;
        var data = new byte[size];
        return GetSystemFirmwareTable(Provider, Dsdt, data, size) == size ? AcpiTable.Read(data) : null;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetSystemFirmwareTable(uint provider, uint table, [Out] byte[]? buffer, uint size);
}
