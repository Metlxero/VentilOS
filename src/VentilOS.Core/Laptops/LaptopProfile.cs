using System.Text.Json.Serialization;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;

namespace VentilOS.Core.Laptops;

public enum EcOperation { Set, Or, And }

/// <summary>Valor propio para un porcentaje concreto, por ejemplo 0 % = 255.</summary>
public sealed record EcOverride(double Percent, int Value, bool Reading, bool Writing);

/// <param name="Slowest">Valor que corresponde al 0 %. Puede ser mayor que <paramref name="Fastest"/>.</param>
/// <param name="Reset">Valor que devuelve el control al firmware. Null si lo hacen las escrituras del perfil.</param>
public sealed record EcFan(
    string Name, byte ReadRegister, byte WriteRegister, bool ReadsWord, bool WritesWord,
    int Slowest, int Fastest, int SlowestRead, int FastestRead, int? Reset, IReadOnlyList<EcOverride> Overrides)
{
    private const double FewestRpm = 500, MostRpm = 9000;

    /// <summary>El chip guarda el tiempo entre vueltas: RPM = este número / valor leído. Null si no se conoce la fórmula.</summary>
    public int? RpmDividend { get; init; }

    /// <returns>Null si el chip no informa RPM. Con 255 el contador se agotó: el ventilador está detenido.</returns>
    public double? ToRpm(int value) =>
        RpmDividend is not { } dividend || value <= 0 ? null : value >= byte.MaxValue ? 0 : Math.Round((double)dividend / value);

    /// <summary>El valor leído puede ser una velocidad de este ventilador.</summary>
    public bool CouldBe(int value) => ToPercent(value) is not null || value == Reset || ToRpm(value) is >= FewestRpm and <= MostRpm;

    public int ToValue(double percent) =>
        Overrides.FirstOrDefault(o => o.Writing && Math.Abs(o.Percent - percent) < 0.06)?.Value
        ?? (int)Math.Round(Slowest + (Fastest - Slowest) * Math.Clamp(percent, 0, 100) / 100, MidpointRounding.AwayFromZero);

    /// <returns>Null si el valor no puede ser una velocidad de este ventilador.</returns>
    public double? ToPercent(int value)
    {
        // Con el valor de reposo manda el firmware y la velocidad real no se conoce.
        if (value == Reset) return null;
        if (Overrides.FirstOrDefault(o => o.Reading && o.Value == value) is { } known) return known.Percent;
        var (low, high) = (Math.Min(SlowestRead, FastestRead), Math.Max(SlowestRead, FastestRead));
        return value < low || value > high ? null : (double)(value - SlowestRead) / (FastestRead - SlowestRead) * 100;
    }
}

/// <summary>Escritura auxiliar, por ejemplo la que pone el chip en modo manual.</summary>
/// <param name="EveryTime">Se repite con cada cambio de velocidad. Si no, solo al tomar el control.</param>
public sealed record EcWrite(byte Register, byte Value, EcOperation Operation, bool EveryTime, byte? Reset, string? Purpose);

/// <summary>Cómo hablar con el ventilador de un modelo exacto de laptop.</summary>
/// <param name="Model">Nombre en el catálogo de origen.</param>
/// <param name="Names">Nombres con los que ese equipo se presenta en el BIOS.</param>
public sealed record LaptopProfile(
    string Model, IReadOnlyList<string> Names, string Author, int PollMilliseconds, bool NeedsReview,
    IReadOnlyList<EcFan> Fans, IReadOnlyList<EcWrite> Writes)
{
    /// <summary>
    /// Registro de cada campo en la tabla DSDT del fabricante. Si está, el equipo tiene que decir lo mismo
    /// para poder usar el perfil.
    /// </summary>
    public IReadOnlyDictionary<string, byte>? Firmware { get; init; }

    /// <summary>Con qué versión se comprobó el control en un equipo real. Null si nadie lo ha confirmado.</summary>
    public string? Tested { get; init; }

    /// <summary>
    /// Se sabe deshacer todo: cada registro tiene valor de vuelta. Un ventilador sin el suyo solo vale si el
    /// perfil cambia un modo manual que sí se devuelve.
    /// </summary>
    [JsonIgnore]
    public bool CanRestore
    {
        get
        {
            var undone = Writes.Where(w => w.Reset is not null).Select(w => w.Register)
                .Concat(Fans.Where(f => f.Reset is not null).Select(f => f.WriteRegister)).ToHashSet();
            var leavesManualMode = Writes.Any(w => w.Reset is { } reset && reset != w.Value);
            return Writes.All(w => undone.Contains(w.Register)) && Fans.All(f => undone.Contains(f.WriteRegister) || leavesManualMode);
        }
    }

    /// <summary>Únicos registros que se pueden escribir con este perfil.</summary>
    [JsonIgnore]
    public IReadOnlySet<byte> Writable => Writes.Select(w => w.Register)
        .Concat(Fans.SelectMany(f => f.WritesWord ? [f.WriteRegister, (byte)(f.WriteRegister + 1)] : new[] { f.WriteRegister })).ToHashSet();

    public CatalogEntry ToEntry(string source) => new(Model, Author, source, Tested is null ? ProfileTrust.Community : ProfileTrust.Verified, CanRestore, NeedsReview) { Names = Names };

    /// <summary>Lo que se escribiría, para mostrarlo antes de pedir permiso.</summary>
    public ControlMethod Describe(string source)
    {
        static string Back(int? value) => value is { } v ? $"registro a {v}" : "lo hace el cambio de modo";
        return new ControlMethod("Chip de la laptop (EC)", source, Author,
        [
            .. Fans.Select(f => new WriteStep($"Registro {f.WriteRegister}", $"de {f.Slowest} (lento) a {f.Fastest} (rápido)",
                $"Velocidad: {f.Name}", Back(f.Reset))),
            .. Writes.Select(w => new WriteStep($"Registro {w.Register}", w.Operation == EcOperation.Set ? $"{w.Value}" : $"{w.Operation} {w.Value}",
                w.Purpose switch
                {
                    null => "El perfil no explica para qué sirve",
                    "Fake thermal zone temperature" => "Le informa al chip una temperatura fija, para que no cambie la velocidad por su cuenta",
                    "Select thermal zone" => "Elige la zona de temperatura que usa el chip",
                    "Set EC to manual control" or "Enable manual EC control" or "Set EC to manual/enabled control mode" => "Pone el ventilador en modo manual",
                    { } other => other,
                }, Back(w.Reset))),
        ]);
    }

    /// <exception cref="InvalidDataException">El perfil pide algo imposible.</exception>
    public void Check()
    {
        bool Bad(int value, bool word) => value < 0 || value > (word ? ushort.MaxValue : byte.MaxValue);
        if (string.IsNullOrWhiteSpace(Model) || Names.Count == 0 || Names.Any(string.IsNullOrWhiteSpace) || Fans.Count is 0 or > 8 || Writes.Count > 32
            || Firmware is { Count: 0 }
            || Fans.Any(f => f.RpmDividend is <= 0 || (f.RpmDividend is not null && f.ReadsWord) || f.Slowest == f.Fastest || f.SlowestRead == f.FastestRead || Bad(f.Slowest, f.WritesWord) || Bad(f.Fastest, f.WritesWord)
                || Bad(f.SlowestRead, true) || Bad(f.FastestRead, true) || Bad(f.Reset ?? 0, f.WritesWord) || (f.WritesWord && f.WriteRegister == 255)
                || (f.ReadsWord && f.ReadRegister == 255) || f.Overrides.Any(o => (o.Writing && Bad(o.Value, f.WritesWord)) || o.Percent is < 0 or > 100)))
            throw new InvalidDataException($"El perfil de {Model} no es válido.");
    }
}
