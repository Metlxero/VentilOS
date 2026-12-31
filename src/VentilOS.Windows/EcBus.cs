using System.Runtime.Versioning;
using LibreHardwareMonitor.PawnIo;
using VentilOS.Core.Laptops;

namespace VentilOS.Windows;

/// <summary>
/// Acceso al chip de una laptop con el módulo firmado de PawnIO que trae LibreHardwareMonitor. Ese módulo
/// solo permite los puertos 0x62 y 0x66.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class EcBus : IEcRegisters, IDisposable
{
    // El mismo cerrojo que usan otros programas de sensores para no mezclar órdenes.
    private const string BusLock = @"Global\Access_EC";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(1);

    private readonly Mutex _lock = new(false, BusLock);
    private readonly Ports _ports = new();
    private readonly EmbeddedController _chip;

    public EcBus() => _chip = new EmbeddedController(_ports);

    public byte Read(byte register) => Locked(() => _chip.Read(register));

    public void Write(byte register, byte value) => Locked(() =>
    {
        _chip.Write(register, value);
        return 0;
    });

    public void Dispose()
    {
        _ports.Close();
        _lock.Dispose();
    }

    private T Locked<T>(Func<T> action)
    {
        try
        {
            if (!_lock.WaitOne(Wait)) throw new IOException("Otro programa está usando el chip.");
        }
        catch (AbandonedMutexException)
        {
            // Otro programa se cerró sin soltarlo: el cerrojo ya es nuestro.
        }

        try
        {
            return action();
        }
        finally
        {
            _lock.ReleaseMutex();
        }
    }

    private sealed class Ports : IEcPorts
    {
        private readonly LpcAcpiEc _module = new();
        public byte ReadPort(byte port) => _module.ReadPort(port);
        public void WritePort(byte port, byte value) => _module.WritePort(port, value);
        public void Close() => _module.Close();
    }
}
