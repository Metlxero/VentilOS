using VentilOS.Core.Hardware;

namespace VentilOS.Core.Safety;

/// <summary>Una familia de ventiladores: los de la placa, los de la tarjeta gráfica o los de una laptop.</summary>
public interface IFanDriver
{
    /// <summary>
    /// Falso cuando el modo original solo lo recuerda el proceso que hizo el primer cambio. Si ese proceso
    /// se cierra de golpe, nadie más puede restaurarlo hasta reiniciar Windows.
    /// </summary>
    bool RestoresFromAnyProcess { get; }

    void Set(string fanId, double percent);

    void SetMode(string fanId, FanMode mode) => throw new IOException("Este ventilador no tiene modos.");

    void Restore(string fanId);
}

/// <summary>Anota qué ventiladores están a cargo del programa. Sobrevive a un cierre inesperado, no a un reinicio.</summary>
public interface IOwnershipLog
{
    IReadOnlyCollection<string> Read();
    void Add(string fanId);
    void Remove(string fanId);
}

/// <summary>
/// Paso obligado de cada cambio de velocidad. Lo anota antes de hacerlo, para que tras un cierre
/// inesperado se sepa qué ventiladores quedaron en manual y se puedan poner a salvo.
/// </summary>
/// <param name="find">Familia a la que pertenece un ventilador, o null si ahora no está disponible.</param>
/// <param name="beforeWrite">Prepara la vigilancia. Si falla, no se escribe.</param>
public sealed class GuardedFans(Func<string, IFanDriver?> find, IOwnershipLog log, Action? beforeWrite = null)
{
    private readonly HashSet<string> _inherited = [.. log.Read()];
    private readonly HashSet<string> _owned = [];

    /// <summary>Quedan ventiladores al 100 % porque se desconoce su modo original.</summary>
    public bool NeedsRestart => _inherited.Count > 0;

    public bool IsOwned(string fanId) => _owned.Contains(fanId) || _inherited.Contains(fanId);

    /// <summary>Pone a salvo lo que dejó un proceso anterior. Se puede repetir.</summary>
    public void Recover()
    {
        foreach (var id in _inherited.Except(_owned).ToArray())
        {
            // Aún no se detectó: se reintenta cuando aparezca.
            if (find(id) is not { } driver) continue;
            try
            {
                if (driver.RestoresFromAnyProcess)
                {
                    driver.Restore(id);
                    _inherited.Remove(id);
                    log.Remove(id);
                }
                else
                {
                    driver.Set(id, 100);
                }
            }
            catch (IOException)
            {
                // Sigue anotado: se reintenta en la próxima detección.
            }
        }
    }

    public void Set(string fanId, double percent) => Take(fanId).Set(fanId, percent);

    public void SetMode(string fanId, FanMode mode) => Take(fanId).SetMode(fanId, mode);

    private IFanDriver Take(string fanId)
    {
        var driver = Require(fanId);
        beforeWrite?.Invoke();
        if (_owned.Add(fanId)) log.Add(fanId);
        return driver;
    }

    public void Restore(string fanId)
    {
        var driver = Require(fanId);
        if (_inherited.Contains(fanId) && !driver.RestoresFromAnyProcess)
        {
            // Lo que hoy parece su modo original es el valor manual que dejó el proceso anterior.
            driver.Set(fanId, 100);
            _owned.Remove(fanId);
            return;
        }

        driver.Restore(fanId);
        _owned.Remove(fanId);
        _inherited.Remove(fanId);
        log.Remove(fanId);
    }

    private IFanDriver Require(string fanId) => find(fanId) ?? throw new IOException($"El ventilador {fanId} no está disponible.");
}
