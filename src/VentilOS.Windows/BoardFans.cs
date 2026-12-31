using System.Runtime.Versioning;
using LibreHardwareMonitor.Hardware;
using VentilOS.Core.Safety;

namespace VentilOS.Windows;

/// <summary>
/// Ventiladores de placa y tarjeta gráfica. Es el único lugar del programa que llama a los métodos de
/// LibreHardwareMonitor que cambian una velocidad: una prueba automática lo comprueba.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class BoardFans(bool isGpu) : IFanDriver
{
    // El mismo cerrojo que usan la librería y otros programas de sensores.
    private const string BusLock = @"Global\Access_ISABUS.HTP.Method";
    private static readonly TimeSpan BusWait = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, IControl> _controls = [];
    private readonly Dictionary<string, float> _last = [];

    public bool RestoresFromAnyProcess => isGpu;

    public void Use(IReadOnlyDictionary<string, IControl> controls)
    {
        _controls.Clear();
        foreach (var (id, control) in controls) _controls[id] = control;
    }

    public bool Has(string fanId) => _controls.ContainsKey(fanId);

    public void Set(string fanId, double percent)
    {
        var control = _controls[fanId];
        var value = (float)Math.Clamp(percent, control.MinSoftwareValue, control.MaxSoftwareValue);
        // La librería ignora un valor repetido, y hay que reescribirlo por si otro programa lo cambió.
        // Una centésima cambia, como mucho, un escalón de los 255 del chip.
        if (_last.TryGetValue(fanId, out var last) && last == value) value += value >= control.MaxSoftwareValue ? -0.01f : 0.01f;
        WithBus(() => control.SetSoftware(value));
        _last[fanId] = value;
    }

    public void Restore(string fanId)
    {
        WithBus(_controls[fanId].SetDefault);
        _last.Remove(fanId);
    }

    /// <summary>
    /// Si el bus está ocupado, la librería no escribe y tampoco avisa. Reservarlo antes convierte ese
    /// silencio en un error, que el motor reintenta.
    /// </summary>
    private void WithBus(Action action)
    {
        if (isGpu)
        {
            action();
            return;
        }

        using var bus = new Mutex(false, BusLock);
        try
        {
            if (!bus.WaitOne(BusWait)) throw new IOException("El chip de la placa está ocupado.");
        }
        catch (AbandonedMutexException)
        {
            // Otro programa se cerró sin soltarlo: el cerrojo ya es nuestro.
        }

        try
        {
            action();
        }
        finally
        {
            bus.ReleaseMutex();
        }
    }
}
