using System.Text.Json.Serialization;

namespace VentilOS.Core.Control;

public enum MixMode { Maximum, Average, Weighted }

public sealed record MixInput(string SensorId, double Weight = 1);

/// <summary>Combina varios sensores en una sola temperatura.</summary>
public sealed class SensorMix
{
    [JsonConstructor]
    public SensorMix(MixMode mode, IReadOnlyList<MixInput> inputs)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentException("Modo de mezcla desconocido.", nameof(mode));
        if (inputs is null || inputs.Count == 0)
            throw new ArgumentException("La mezcla necesita al menos un sensor.", nameof(inputs));
        if (inputs.Any(i => i is null || string.IsNullOrWhiteSpace(i.SensorId) || !double.IsFinite(i.Weight) || i.Weight <= 0))
            throw new ArgumentException("Cada sensor necesita identificador y un peso mayor que cero.", nameof(inputs));
        if (inputs.DistinctBy(i => i.SensorId).Count() != inputs.Count)
            throw new ArgumentException("Hay sensores repetidos en la mezcla.", nameof(inputs));

        Mode = mode;
        Inputs = [.. inputs];
    }

    public MixMode Mode { get; }

    public IReadOnlyList<MixInput> Inputs { get; }

    /// <summary>
    /// Devuelve null si falta cualquier sensor. Calcular con los restantes ocultaría
    /// la pérdida justo del componente que se está calentando.
    /// </summary>
    public double? Evaluate(Func<string, double?> validTemperature)
    {
        var values = new double[Inputs.Count];
        for (var i = 0; i < values.Length; i++)
        {
            if (validTemperature(Inputs[i].SensorId) is not { } value) return null;
            values[i] = value;
        }

        return Mode switch
        {
            MixMode.Maximum => values.Max(),
            MixMode.Average => values.Average(),
            _ => values.Select((v, i) => v * Inputs[i].Weight).Sum() / Inputs.Sum(i => i.Weight),
        };
    }
}
