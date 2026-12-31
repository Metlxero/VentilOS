namespace VentilOS.Core.Laptops;

/// <summary>Batería según Windows, para comprobar que el chip se está leyendo bien.</summary>
public sealed record BatteryFacts(double FullChargeMilliwattHours, double Millivolts);

/// <summary>
/// RPM de una Lenovo, leídas del chip. Su firmware pone la velocidad en el campo FANS, y el controlador
/// yogafan de Linux documenta que son centenas de RPM. El firmware llega a esa memoria por otra puerta, así
/// que antes de mostrar nada se comprueba que aquí se ve lo mismo: la batería, que está al lado, tiene que
/// coincidir con lo que dice Windows. Recibe solo una función de lectura: no puede escribir.
/// </summary>
public sealed class LenovoFanSpeed
{
    private const string Speed = "FANS", FullCharge = "B1FC", Voltage = "B1FV";
    private const double RpmPerUnit = 100, MilliwattHoursPerUnit = 10;
    private const int MostRpm = 8000, Attempts = 4, MostTries = 5;
    // El voltaje cambia con el uso entre una lectura y la otra. La capacidad casi no.
    private const double ChargeMargin = 0.03, VoltageMargin = 0.05;
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(3), ConfirmEvery = TimeSpan.FromSeconds(30);

    private readonly Func<byte, byte> _read;
    private readonly byte _speed, _charge, _voltage;
    private DateTimeOffset? _polled, _asked;
    private int _tries;

    private LenovoFanSpeed(Func<byte, byte> read, byte speed, byte charge, byte voltage) =>
        (_read, _speed, _charge, _voltage) = (read, speed, charge, voltage);

    /// <summary>La batería coincidió: se está leyendo la memoria correcta.</summary>
    public bool IsConfirmed { get; private set; }

    /// <summary>Se comprobó varias veces y no coincide.</summary>
    public bool IsRejected => !IsConfirmed && _tries >= MostTries;

    /// <summary>Null si no se ha comprobado o si la última lectura no es de fiar.</summary>
    public double? Rpm { get; private set; }

    public string Facts { get; private set; } = "falta comprobarlas con la batería";

    /// <returns>Null si el firmware de este equipo no declara los tres datos donde se esperan.</returns>
    public static LenovoFanSpeed? Find(AcpiTable? firmware, Func<byte, byte> read) =>
        firmware?.Registers([Speed]) is { } speed && firmware.Registers([FullCharge, Voltage], bits: 16) is { } battery
            ? new LenovoFanSpeed(read, speed[Speed], battery[FullCharge], battery[Voltage]) : null;

    /// <summary>Toca pedirle a Windows los datos de la batería.</summary>
    public bool WantsBattery(DateTimeOffset now)
    {
        if (IsConfirmed || IsRejected || (_asked is { } last && now - last < ConfirmEvery && now >= last)) return false;
        _asked = now;
        return true;
    }

    /// <param name="battery">Null si Windows no la informa.</param>
    public void Confirm(BatteryFacts? battery)
    {
        if (IsConfirmed || IsRejected) return;
        _tries++;
        if (battery is null)
        {
            Facts = "no se pueden comprobar: Windows no informa la batería";
            return;
        }

        try
        {
            var (charge, voltage) = (Word(_charge) * MilliwattHoursPerUnit, (double)Word(_voltage));
            IsConfirmed = Near(charge, battery.FullChargeMilliwattHours, ChargeMargin) && Near(voltage, battery.Millivolts, VoltageMargin);
            Facts = FormattableString.Invariant(
                $"{(IsConfirmed ? "confirmadas" : "no coinciden")} con la batería, capacidad {charge:0} y {battery.FullChargeMilliwattHours:0} mWh, voltaje {voltage:0} y {battery.Millivolts:0} mV, registro {_speed}");
        }
        catch (IOException e)
        {
            Facts = $"no se pudieron comprobar: {e.Message}";
        }
    }

    public void Poll(DateTimeOffset now)
    {
        if (!IsConfirmed || (_polled is { } last && now - last < PollEvery && now >= last)) return;
        _polled = now;
        // Si el chip no contesta, la velocidad anterior ya no vale.
        Rpm = null;
        var rpm = Steady(() => _read(_speed)) * RpmPerUnit;
        if (rpm <= MostRpm) Rpm = rpm;
    }

    private int Word(byte register) => Steady(() => _read(register) | _read((byte)(register + 1)) << 8);

    /// <summary>Windows usa la misma puerta y puede colarse en medio: solo vale un dato que sale igual dos veces seguidas.</summary>
    private static int Steady(Func<int> read)
    {
        var last = read();
        for (var i = 1; i < Attempts; i++)
        {
            var next = read();
            if (next == last) return next;
            last = next;
        }

        throw new IOException("El chip contestó algo distinto cada vez.");
    }

    private static bool Near(double found, double expected, double margin) =>
        found > 0 && expected > 0 && Math.Abs(found - expected) <= expected * margin;
}
