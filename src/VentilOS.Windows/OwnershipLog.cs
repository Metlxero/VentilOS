using System.Runtime.Versioning;
using Microsoft.Win32;
using VentilOS.Core;
using VentilOS.Core.Safety;

namespace VentilOS.Windows;

/// <summary>
/// Clave volátil del registro: Windows la borra al reiniciar, que es justo cuando la placa recupera su
/// modo original. Solo un administrador puede cambiarla.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OwnershipLog : IOwnershipLog
{
    private const string Path = @"SOFTWARE\" + AppInfo.Name + @"\EnUso";

    public IReadOnlyCollection<string> Read()
    {
        using var root = Root();
        using var key = root.OpenSubKey(Path);
        return key?.GetValueNames() ?? [];
    }

    public void Add(string fanId)
    {
        using var root = Root();
        using var key = root.CreateSubKey(Path, writable: true, RegistryOptions.Volatile);
        key.SetValue(fanId, 1, RegistryValueKind.DWord);
    }

    public void Remove(string fanId)
    {
        using var root = Root();
        using var key = root.OpenSubKey(Path, writable: true);
        key?.DeleteValue(fanId, throwOnMissingValue: false);
    }

    private static RegistryKey Root() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
}
