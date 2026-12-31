using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using VentilOS.Core.Automation;

namespace VentilOS.App.Services;

/// <summary>Lo que hace falta saber de la sesión de la persona. El servicio no puede verlo.</summary>
public interface IDesktop
{
    /// <param name="withPrograms">Solo se consultan los programas abiertos si alguna regla los usa.</param>
    Surroundings Look(bool withPrograms);
}

public sealed class Desktop(TimeProvider clock) : IDesktop
{
    private static readonly IReadOnlySet<string> None = new HashSet<string>();

    public Surroundings Look(bool withPrograms) =>
        new(withPrograms ? Programs() : None, OperatingSystem.IsWindows() ? OnBattery() : null, TimeOnly.FromDateTime(clock.GetLocalNow().DateTime));

    public static IReadOnlySet<string> Programs()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                try
                {
                    names.Add(process.ProcessName);
                }
                catch (InvalidOperationException)
                {
                    // Se cerró mientras se miraba.
                }
            }

        return names;
    }

    [SupportedOSPlatform("windows")]
    private static bool? OnBattery()
    {
        const byte noBattery = 128, unknown = 255;
        if (!GetSystemPowerStatus(out var power) || power.Battery == unknown || (power.Battery & noBattery) != 0) return null;
        return power.Line == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte Line, Battery, Percent, Saver;
        public int Remaining, Full;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);
}

/// <summary>Ctrl + Alt + F6 a F10, desde cualquier programa. Con AltGr y F no se escribe ningún símbolo.</summary>
[SupportedOSPlatform("windows")]
public sealed class Hotkeys : IDisposable
{
    private const uint Alt = 1, Control = 2, NoRepeat = 0x4000, F6 = 0x75, Pressed = 0x0312, Quit = 0x0012;
    private readonly Thread _thread;
    private readonly TaskCompletionSource<uint> _id = new();

    /// <param name="press">Recibe de 0 a <paramref name="count"/> - 1, en un hilo propio.</param>
    public Hotkeys(int count, Action<int> press)
    {
        _thread = new Thread(() =>
        {
            for (var i = 0; i < count; i++) RegisterHotKey(0, i, Alt | Control | NoRepeat, F6 + (uint)i);
            // Crea la cola de mensajes antes de que alguien pueda pedir el cierre.
            PeekMessage(out _, 0, 0, 0, 0);
            _id.SetResult(GetCurrentThreadId());
            while (GetMessage(out var message, 0, 0, 0) > 0)
                if (message.Id == Pressed) press((int)message.W);
            for (var i = 0; i < count; i++) UnregisterHotKey(0, i);
        }) { IsBackground = true, Name = "Atajos" };
        _thread.Start();
    }

    public void Dispose()
    {
        PostThreadMessage(_id.Task.Result, Quit, 0, 0);
        _thread.Join(TimeSpan.FromSeconds(1));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint W, L;
        public uint Time;
        public int X, Y;
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")] private static extern int GetMessage(out Message message, nint window, uint first, uint last);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out Message message, nint window, uint first, uint last, uint remove);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, nint w, nint l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
}

/// <summary>Ocupa el procesador para la prueba térmica, sin impedir que se use la computadora.</summary>
public sealed class CpuLoad : IDisposable
{
    private volatile bool _stop;

    public CpuLoad()
    {
        for (var i = 0; i < Environment.ProcessorCount; i++)
            new Thread(Work) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "Prueba térmica" }.Start();
    }

    public void Dispose() => _stop = true;

    private void Work()
    {
        var x = 1.0001;
        while (!_stop)
            for (var i = 0; i < 100_000; i++) x = Math.Sqrt(x * x + 1.1) / 1.0003 + Math.Sin(x);
        GC.KeepAlive(x);
    }
}
