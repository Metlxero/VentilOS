using System.Text.Json;
using System.Text.Json.Serialization;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Machine;

namespace VentilOS.Core.Ipc;

/// <summary>Algo que el programa escribiría en el equipo, explicado antes de pedir permiso.</summary>
public sealed record WriteStep(string Target, string Values, string Purpose, string Restore);

/// <summary>Cómo se controlarían los ventiladores de este equipo y de dónde salió ese dato.</summary>
public sealed record ControlMethod(string Name, string Source, string Author, IReadOnlyList<WriteStep> Writes);

/// <summary>Descripción del equipo que el servicio envía al conectar y cada vez que cambia.</summary>
/// <param name="DriverInstalled">Está PawnIO, necesario para leer el procesador y la RAM.</param>
/// <param name="NeedsRestart">Un fallo anterior dejó un ventilador al 100 % hasta reiniciar Windows.</param>
/// <param name="Conflicts">Otros programas abiertos que también controlan ventiladores.</param>
/// <param name="CatalogVersion">Catálogo de laptops que usa el servicio.</param>
/// <param name="Notes">Detalles técnicos para el informe. Sin números de serie ni datos personales.</param>
public sealed record HardwareReport(
    string ServiceVersion, MachineIdentity Machine, bool DriverInstalled, SupportReport Support, ControlMethod? Method,
    IReadOnlyList<SensorDescriptor> Sensors, IReadOnlyList<FanDescriptor> Fans,
    bool NeedsRestart, IReadOnlyList<string> Conflicts, IReadOnlyList<string> Notes, int CatalogVersion = 0);

public sealed record CommandReply(long Number, CommandResult Result);

/// <summary>Una línea del servicio a la aplicación: lleva el informe, el estado o una respuesta.</summary>
public sealed record FeedMessage(int Version, HardwareReport? Report = null, ControlState? State = null, CommandReply? Reply = null);

/// <summary>Una línea de la aplicación al servicio.</summary>
public sealed record CommandMessage(int Version, long Number, ControlCommand Command);

/// <summary>
/// Canal local entre la aplicación y el servicio, en líneas de JSON. La aplicación solo puede pedir
/// porcentajes o modos por ventilador: no existe ningún mensaje que lleve registros ni direcciones.
/// </summary>
public static class FeedProtocol
{
    public const string PipeName = "VentilOS.Control";
    public const int Version = 3;
    public const int MaximumLine = 2 * 1024 * 1024;
    private const int MaximumItems = 512;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 24,
    };

    public static byte[] Write(FeedMessage message) => Line(message);

    public static byte[] Write(CommandMessage message) => Line(message);

    /// <exception cref="InvalidDataException">La línea no respeta el formato.</exception>
    public static FeedMessage Read(ReadOnlySpan<byte> line)
    {
        // Otra versión puede tener campos distintos: se mira el número antes que nada.
        if (VersionOf(line) is var version && version != Version) return new FeedMessage(version);
        var message = Parse<FeedMessage>(line);
        if (new object?[] { message.Report, message.State, message.Reply }.Count(p => p is not null) != 1)
            throw new InvalidDataException("Mensaje incompleto.");
        if (message.Report is { } report)
        {
            if (report.Sensors.Count > MaximumItems || report.Fans.Count > MaximumItems) throw new InvalidDataException("Demasiados elementos.");
            if (report.Sensors.DistinctBy(s => s.Id).Count() != report.Sensors.Count || report.Fans.DistinctBy(f => f.Id).Count() != report.Fans.Count)
                throw new InvalidDataException("Identificadores repetidos.");
        }

        return message;
    }

    /// <exception cref="InvalidDataException">La orden no es válida. El servicio cierra esa conexión.</exception>
    public static CommandMessage ReadCommand(ReadOnlySpan<byte> line)
    {
        if (VersionOf(line) != Version) throw new InvalidDataException("Versión distinta.");
        var message = Parse<CommandMessage>(line);
        if (message.Command is SetPlan plan) plan.Plan.Check();
        return message;
    }

    private static int VersionOf(ReadOnlySpan<byte> line) => Parse<VersionOnly>(line).Version;

    private static byte[] Line<T>(T message) => [.. JsonSerializer.SerializeToUtf8Bytes(message, Json), (byte)'\n'];

    private static T Parse<T>(ReadOnlySpan<byte> line)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(line, Json) ?? throw new InvalidDataException("Mensaje vacío.");
        }
        catch (Exception e) when (e is JsonException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("Mensaje ilegible.", e);
        }
    }

    private sealed record VersionOnly(int Version);
}

/// <summary>Separa en líneas lo que llega por el canal, con un tamaño máximo.</summary>
public sealed class LineReader(Stream stream)
{
    private readonly byte[] _buffer = new byte[16 * 1024];
    private readonly MemoryStream _line = new();
    private int _start, _end;

    /// <returns>Null cuando el otro lado cerró el canal.</returns>
    public async ValueTask<byte[]?> ReadAsync(CancellationToken stop)
    {
        while (true)
        {
            var found = Array.IndexOf(_buffer, (byte)'\n', _start, _end - _start);
            var until = found < 0 ? _end : found;
            _line.Write(_buffer, _start, until - _start);
            if (_line.Length > FeedProtocol.MaximumLine) throw new InvalidDataException("Mensaje demasiado largo.");
            if (found >= 0)
            {
                _start = found + 1;
                var line = _line.ToArray();
                _line.SetLength(0);
                return line;
            }

            (_start, _end) = (0, await stream.ReadAsync(_buffer, stop));
            if (_end == 0) return null;
        }
    }
}
