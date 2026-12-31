using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;
using VentilOS.Core.Laptops;
using VentilOS.Core.Safety;

namespace VentilOS.Windows;

/// <summary>Controlador de energía que Lenovo instala en sus laptops. Es el que usan sus propios programas.</summary>
[SupportedOSPlatform("windows")]
internal sealed class LenovoPower : ILenovoPower
{
    private const string Device = @"\\.\EnergyDrv";
    private const uint CallDytc = 0x8310213C, ReadAccess = 0x80000000, ShareAll = 3, OpenExisting = 3;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);
    private bool _stuck;

    public uint Ask(uint order)
    {
        // Una llamada que no vuelve deja un hilo ocupado: no se insiste.
        if (_stuck) throw new IOException("El controlador de Lenovo dejó de responder.");
        uint answer = 0;
        if (!TimeLimit.Run(() => answer = Call(order), Limit))
        {
            _stuck = true;
            throw new IOException("El controlador de Lenovo no respondió a tiempo.");
        }

        return answer;
    }

    private static uint Call(uint order)
    {
        using var device = CreateFile(Device, ReadAccess, ShareAll, 0, OpenExisting, 0, 0);
        if (device.IsInvalid) throw Error("No se pudo abrir el controlador de Lenovo");
        if (!DeviceIoControl(device, CallDytc, ref order, sizeof(uint), out var answer, sizeof(uint), out var size, 0)) throw Error("El controlador de Lenovo dio un error");
        return size == sizeof(uint) ? answer : throw new IOException("El controlador de Lenovo contestó algo inesperado.");
    }

    private static IOException Error(string what)
    {
        var error = new Win32Exception(Marshal.GetLastPInvokeError());
        return new IOException($"{what} ({error.NativeErrorCode}).", error);
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, ref uint input, int inputSize, out uint output, int outputSize, out int returned, nint overlapped);
}
