using VentilOS.Core.Safety;

namespace VentilOS.Core.Laptops;

/// <summary>
/// Ventiladores de una laptop según su perfil. El modo manual suele ser común a todos: mientras se
/// controla alguno, los que no tienen orden van al máximo, y solo al soltar el último vuelve el firmware.
/// </summary>
public sealed class EcFans(LaptopProfile profile, IEcRegisters chip) : IFanDriver
{
    private const string Prefix = "ec/fan/";
    private const double DriftPercent = 15;
    private const int RestoreAttempts = 10;

    private readonly Dictionary<int, double> _commanded = [];
    private readonly double?[] _percent = new double?[profile.Fans.Count], _rpm = new double?[profile.Fans.Count];
    private readonly IReadOnlySet<byte> _writable = profile.Writable;
    private DateTimeOffset _lastPoll;
    private DateTimeOffset _lastWrite;

    public LaptopProfile Profile => profile;
    public bool RestoresFromAnyProcess => true;

    public static string IdOf(int index) => Prefix + index;

    public bool Has(string fanId) => fanId.StartsWith(Prefix, StringComparison.Ordinal)
        && int.TryParse(fanId.AsSpan(Prefix.Length), out var i) && i >= 0 && i < profile.Fans.Count;

    /// <summary>Última velocidad que informó el chip, en porcentaje.</summary>
    public double? PercentOf(int index) => _percent[index];

    /// <summary>Últimas RPM que informó el chip, si el perfil sabe calcularlas.</summary>
    public double? RpmOf(int index) => _rpm[index];

    /// <summary>
    /// Lee cada ventilador sin escribir nada y mira si el valor puede ser una velocidad. Si no encaja, el
    /// perfil no corresponde a este equipo y no se ofrece control.
    /// </summary>
    public bool LooksRight()
    {
        for (var i = 0; i < profile.Fans.Count; i++)
        {
            var fits = false;
            for (var attempt = 0; attempt < 10 && !fits; attempt++)
                fits = profile.Fans[i].CouldBe(ReadSpeed(profile.Fans[i]));

            if (!fits) return false;
        }

        return true;
    }

    /// <summary>Lee las velocidades y repite la orden si el chip la descartó o si toca renovarla.</summary>
    public void Poll(DateTimeOffset now)
    {
        var every = TimeSpan.FromMilliseconds(Math.Clamp(profile.PollMilliseconds, 1000, 5000));
        if (now - _lastPoll < every) return;
        _lastPoll = now;
        // Si el chip no responde, la velocidad anterior ya no vale.
        Array.Clear(_percent);
        Array.Clear(_rpm);
        var drifted = false;
        for (var i = 0; i < profile.Fans.Count; i++)
        {
            var value = ReadSpeed(profile.Fans[i]);
            _percent[i] = profile.Fans[i].ToPercent(value);
            _rpm[i] = profile.Fans[i].ToRpm(value);
            drifted |= value == profile.Fans[i].Reset || (_percent[i] is { } p && Math.Abs(p - Target(i)) > DriftPercent);
        }

        if (_commanded.Count > 0 && (drifted || now - _lastWrite >= every)) Apply(takeOver: drifted, now);
    }

    public void Set(string fanId, double percent)
    {
        var first = _commanded.Count == 0;
        _commanded[IndexOf(fanId)] = Math.Clamp(percent, 0, 100);
        try
        {
            Apply(takeOver: first, null);
        }
        catch (IOException) when (first)
        {
            // Falló a medias: la próxima vez hay que volver a tomar el control desde el principio.
            _commanded.Clear();
            throw;
        }
    }

    public void Restore(string fanId)
    {
        var index = IndexOf(fanId);
        var others = _commanded.Keys.Any(i => i != index);
        if (others)
        {
            _commanded.Remove(index);
            Apply(takeOver: false, null);
            return;
        }

        IOException? failure = null;
        for (var attempt = 0; attempt < RestoreAttempts; attempt++)
        {
            try
            {
                foreach (var write in profile.Writes)
                    if (write.Reset is { } reset) Write(write.Register, reset);
                foreach (var fan in profile.Fans)
                    if (fan.Reset is { } reset) WriteSpeed(fan, reset);
                _commanded.Clear();
                return;
            }
            catch (IOException e)
            {
                failure = e;
            }
        }

        throw failure!;
    }

    private double Target(int index) => _commanded.GetValueOrDefault(index, 100);

    private void Apply(bool takeOver, DateTimeOffset? now)
    {
        if (now is { } moment) _lastWrite = moment;
        foreach (var write in profile.Writes)
        {
            if (!takeOver && !write.EveryTime) continue;
            Write(write.Register, write.Operation switch
            {
                EcOperation.Or => (byte)(chip.Read(write.Register) | write.Value),
                EcOperation.And => (byte)(chip.Read(write.Register) & write.Value),
                _ => write.Value,
            });
        }

        for (var i = 0; i < profile.Fans.Count; i++) WriteSpeed(profile.Fans[i], profile.Fans[i].ToValue(Target(i)));
    }

    private int ReadSpeed(EcFan fan) => fan.ReadsWord
        ? chip.Read(fan.ReadRegister) | (chip.Read((byte)(fan.ReadRegister + 1)) << 8)
        : chip.Read(fan.ReadRegister);

    private void WriteSpeed(EcFan fan, int value)
    {
        Write(fan.WriteRegister, (byte)value);
        if (fan.WritesWord) Write((byte)(fan.WriteRegister + 1), (byte)(value >> 8));
    }

    private void Write(byte register, byte value)
    {
        // Última barrera: solo los registros que se le mostraron a la persona.
        if (!_writable.Contains(register)) throw new InvalidOperationException($"El perfil no permite escribir el registro {register}.");
        chip.Write(register, value);
    }

    private int IndexOf(string fanId) => Has(fanId) ? int.Parse(fanId.AsSpan(Prefix.Length)) : throw new ArgumentException("Ventilador desconocido.", nameof(fanId));
}
