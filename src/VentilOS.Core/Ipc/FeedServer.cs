using System.Collections.Concurrent;
using System.IO.Pipes;
using VentilOS.Core.Control;

namespace VentilOS.Core.Ipc;

/// <summary>Reparte el estado a las aplicaciones conectadas y atiende sus órdenes.</summary>
/// <param name="createPipe">Crea el canal. En Windows aplica los permisos de acceso.</param>
/// <param name="execute">Atiende una orden ya validada y publica el estado nuevo antes de volver.</param>
public sealed class FeedServer(Func<NamedPipeServerStream> createPipe, Func<ControlCommand, CommandResult> execute)
{
    /// <summary>Varias sesiones de Windows pueden tener la aplicación abierta a la vez.</summary>
    public const int MaximumClients = 4;
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private sealed record Published(byte[]? Report, byte[]? State, TaskCompletionSource Changed);

    private readonly Lock _gate = new();
    private Published _published = new(null, null, NewSignal());
    private int _clients;

    /// <summary>Sin nadie conectado ni ventiladores a cargo no hace falta leer el hardware.</summary>
    public bool HasClients => Volatile.Read(ref _clients) > 0;

    /// <summary>Error al crear el canal. Solo informativo.</summary>
    public event Action<Exception>? Failed;

    // El estado anterior podría hablar de sensores que ya no existen.
    public void Publish(HardwareReport report) => Update(p => p with
    {
        Report = FeedProtocol.Write(new FeedMessage(FeedProtocol.Version, Report: report)), State = null,
    });

    public void Publish(ControlState state) => Update(p => p with
    {
        State = FeedProtocol.Write(new FeedMessage(FeedProtocol.Version, State: state)),
    });

    public Task RunAsync(CancellationToken stop) =>
        Task.WhenAll(Enumerable.Range(0, MaximumClients).Select(_ => ServeAsync(stop)));

    private async Task ServeAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var pipe = createPipe();
                await pipe.WaitForConnectionAsync(stop);
                Interlocked.Increment(ref _clients);
                try
                {
                    await TalkAsync(pipe, stop);
                }
                finally
                {
                    Interlocked.Decrement(ref _clients);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException
                                          or UnauthorizedAccessException or ObjectDisposedException)
            {
                // La aplicación se cerró, dejó de leer o envió algo inválido: se libera el lugar para otra.
                var refused = e is UnauthorizedAccessException;
                if (refused) Failed?.Invoke(e);
                try
                {
                    await Task.Delay(refused ? RetryDelay : TimeSpan.FromMilliseconds(100), stop);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task TalkAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var replies = new ConcurrentQueue<CommandReply>();
        var send = SendAsync(pipe, replies, ended.Token);
        var receive = ReceiveAsync(pipe, replies, ended.Token);
        var first = await Task.WhenAny(send, receive);
        await ended.CancelAsync();
        try
        {
            await Task.WhenAll(send, receive);
        }
        catch (OperationCanceledException)
        {
            // Una mitad terminó y se detuvo la otra.
        }

        await first;
    }

    private async Task ReceiveAsync(Stream pipe, ConcurrentQueue<CommandReply> replies, CancellationToken stop)
    {
        // Sin este paso, una orden que ya espera se atendería antes de empezar a enviar.
        await Task.Yield();
        var lines = new LineReader(pipe);
        while (await lines.ReadAsync(stop) is { } line)
        {
            var message = FeedProtocol.ReadCommand(line);
            replies.Enqueue(new CommandReply(message.Number, execute(message.Command)));
            Update(p => p);
        }
    }

    private async Task SendAsync(Stream pipe, ConcurrentQueue<CommandReply> replies, CancellationToken stop)
    {
        byte[]? sentReport = null, sentState = null;
        while (true)
        {
            // Las respuestas se recogen antes que el estado: así nunca llegan antes del cambio que confirman.
            var signal = Volatile.Read(ref _published).Changed;
            var ready = new List<CommandReply>();
            while (replies.TryDequeue(out var reply)) ready.Add(reply);
            var published = Volatile.Read(ref _published);

            if (published.Report is { } report && !ReferenceEquals(report, sentReport)) await WriteAsync(pipe, sentReport = report, stop);
            if (published.State is { } state && !ReferenceEquals(state, sentState)) await WriteAsync(pipe, sentState = state, stop);
            foreach (var reply in ready) await WriteAsync(pipe, FeedProtocol.Write(new FeedMessage(FeedProtocol.Version, Reply: reply)), stop);

            await signal.Task.WaitAsync(stop);
        }
    }

    private static async Task WriteAsync(Stream pipe, byte[] line, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(WriteTimeout);
        await pipe.WriteAsync(line, timeout.Token);
        await pipe.FlushAsync(timeout.Token);
    }

    private void Update(Func<Published, Published> change)
    {
        TaskCompletionSource changed;
        lock (_gate)
        {
            changed = _published.Changed;
            Volatile.Write(ref _published, change(_published) with { Changed = NewSignal() });
        }

        changed.SetResult();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
