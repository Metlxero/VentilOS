using System.Text.Json;
using System.Text.Json.Serialization;
using VentilOS.Core.Hardware;
using VentilOS.Core.Machine;

namespace VentilOS.Core.Ipc;

/// <summary>Descripción del equipo que el servicio envía al conectar y cada vez que cambia.</summary>
/// <param name="DriverInstalled">Está PawnIO, necesario para leer el procesador y la RAM.</param>
/// <param name="Notes">Detalles técnicos para el informe. Sin números de serie ni datos personales.</param>
public sealed record HardwareReport(
    string ServiceVersion, MachineIdentity Machine, bool DriverInstalled,
    IReadOnlyList<SensorDescriptor> Sensors, IReadOnlyList<FanDescriptor> Fans, IReadOnlyList<string> Notes);

/// <summary>Una línea del canal: lleva el informe o una lectura, nunca ambos.</summary>
public sealed record FeedMessage(int Version, HardwareReport? Report = null, HardwareSnapshot? Snapshot = null);

/// <summary>
/// Canal de un solo sentido: el servicio escribe y la aplicación lee. El servicio no lee nada,
/// así que ningún programa puede pedirle que toque el hardware por aquí.
/// </summary>
public static class FeedProtocol
{
    public const string PipeName = "VentilOS.Sensors";
    public const int Version = 1;
    public const int MaximumLine = 512 * 1024;
    private const int MaximumItems = 512;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 16,
    };

    public static byte[] Write(FeedMessage message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message, Json);
        return [.. body, (byte)'\n'];
    }

    /// <exception cref="InvalidDataException">La línea no respeta el formato.</exception>
    public static FeedMessage Read(ReadOnlySpan<byte> line)
    {
        FeedMessage? message;
        try
        {
            message = JsonSerializer.Deserialize<FeedMessage>(line, Json);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Mensaje ilegible.", e);
        }

        if (message is null) throw new InvalidDataException("Mensaje vacío.");
        if (message.Version != Version) return message;
        if (message.Report is null == message.Snapshot is null) throw new InvalidDataException("Mensaje incompleto.");
        if (message.Report is { } report)
        {
            if (report.Sensors.Count > MaximumItems || report.Fans.Count > MaximumItems)
                throw new InvalidDataException("Demasiados elementos.");
            if (report.Sensors.Select(s => s.Id).Distinct().Count() != report.Sensors.Count
                || report.Fans.Select(f => f.Id).Distinct().Count() != report.Fans.Count)
                throw new InvalidDataException("Identificadores repetidos.");
        }

        return message;
    }
}
