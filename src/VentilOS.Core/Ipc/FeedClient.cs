using System.IO.Pipes;
using System.Threading.Channels;
using VentilOS.Core.Control;

namespace VentilOS.Core.Ipc;

public enum FeedStatus
{
    /// <summary>Aún no se sabe si el servicio responde.</summary>
    Connecting,
    Connected,
    /// <summary>El servicio no está instalado, está detenido o no responde.</summary>
    Unavailable,
    /// <summary>El servicio es de otra versión.</summary>
    Incompatible,
}

/// <param name="Reply">Última respuesta del servicio a una orden de esta aplicación.</param>
public sealed record FeedState(FeedStatus Status, HardwareReport? Report = null, ControlState? Control = null, CommandReply? Reply = null);

/// <summary>Recibe el estado del servicio, le envía órdenes y se vuelve a conectar solo.</summary>
public sealed class FeedClient : IDisposable
{
    private readonly string _pipe;
    private readonly TimeSpan _retry;
    private readonly CancellationTokenSource _stop = new();
    private FeedState _state = new(FeedStatus.Connecting);
    private Channel<CommandMessage>? _outgoing;
    private long _number;

    public FeedClient(string pipe = FeedProtocol.PipeName, TimeSpan? retry = null)
    {
        _pipe = pipe;
        _retry = retry ?? TimeSpan.FromSeconds(2);
        _ = Task.Run(RunAsync);
    }

    public FeedState State => Volatile.Read(ref _state);

    /// <summary>Envía una orden sin esperar. Si no hay conexión se descarta: no debe aplicarse más tarde por sorpresa.</summary>
    /// <returns>Número de la orden, para reconocer su respuesta. Null si no se envió.</returns>
    public long? Send(ControlCommand command)
    {
        var number = Interlocked.Increment(ref _number);
        return Volatile.Read(ref _outgoing)?.Writer.TryWrite(new CommandMessage(FeedProtocol.Version, number, command)) == true ? number : null;
    }

    public void Dispose() => _stop.Cancel();

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var status = FeedStatus.Unavailable;
            try
            {
                await using var pipe = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(_retry, _stop.Token);
                // Conectado, pero la primera lectura puede tardar unos segundos.
                Volatile.Write(ref _state, new FeedState(FeedStatus.Connecting));
                if (!await TalkAsync(pipe)) status = FeedStatus.Incompatible;
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException
                                          or InvalidDataException or OperationCanceledException)
            {
                // Se informa como no disponible y se reintenta.
            }

            Volatile.Write(ref _state, new FeedState(status));
            try
            {
                await Task.Delay(_retry, _stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <returns>Falso si el servicio usa otra versión del formato.</returns>
    private async Task<bool> TalkAsync(Stream pipe)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        var outgoing = Channel.CreateBounded<CommandMessage>(64);
        var sending = SendAsync(pipe, outgoing.Reader, ended.Token);
        try
        {
            var lines = new LineReader(pipe);
            while (await lines.ReadAsync(_stop.Token) is { } line)
            {
                var message = FeedProtocol.Read(line);
                if (message.Version != FeedProtocol.Version) return false;
                Accept(message);
                Volatile.Write(ref _outgoing, outgoing);
            }

            return true;
        }
        finally
        {
            Volatile.Write(ref _outgoing, null);
            await ended.CancelAsync();
            try
            {
                await sending;
            }
            catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
            {
                // El canal ya se cerró.
            }
        }
    }

    private static async Task SendAsync(Stream pipe, ChannelReader<CommandMessage> outgoing, CancellationToken stop)
    {
        await foreach (var message in outgoing.ReadAllAsync(stop))
        {
            await pipe.WriteAsync(FeedProtocol.Write(message), stop);
            await pipe.FlushAsync(stop);
        }
    }

    private void Accept(FeedMessage message) => Volatile.Write(ref _state, message switch
    {
        { Report: { } report } => _state with { Report = report, Control = null },
        // Hasta tener el primer estado no hay nada que mostrar.
        { State: { } state } when _state.Report is not null => _state with { Status = FeedStatus.Connected, Control = state },
        { Reply: { } reply } => _state with { Reply = reply },
        _ => _state,
    });
}
