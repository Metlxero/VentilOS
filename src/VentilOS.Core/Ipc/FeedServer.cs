using System.IO.Pipes;
using VentilOS.Core.Hardware;

namespace VentilOS.Core.Ipc;

/// <summary>Reparte las lecturas a las aplicaciones conectadas. Solo escribe: nunca lee de ellas.</summary>
/// <param name="createPipe">Crea el canal. En Windows aplica los permisos de acceso.</param>
public sealed class FeedServer(Func<NamedPipeServerStream> createPipe)
{
    /// <summary>Varias sesiones de Windows pueden tener la aplicación abierta a la vez.</summary>
    public const int MaximumClients = 4;
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

    private sealed record State(byte[]? Report, int ReportNumber, byte[]? Snapshot, TaskCompletionSource Changed);

    private readonly Lock _gate = new();
    private State _state = new(null, 0, null, NewSignal());
    private int _clients;

    /// <summary>Sin nadie conectado no hace falta leer el hardware.</summary>
    public bool HasClients => Volatile.Read(ref _clients) > 0;

    /// <summary>Error al crear el canal o al enviar. Solo informativo.</summary>
    public event Action<Exception>? Failed;

    public void Publish(HardwareReport report) => Update(s => s with
    {
        Report = FeedProtocol.Write(new FeedMessage(FeedProtocol.Version, report, null)),
        ReportNumber = s.ReportNumber + 1,
        // Una lectura anterior podría hablar de sensores que ya no existen.
        Snapshot = null,
    });

    public void Publish(HardwareSnapshot snapshot) => Update(s => s with
    {
        Snapshot = FeedProtocol.Write(new FeedMessage(FeedProtocol.Version, null, snapshot)),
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
                    await SendAsync(pipe, stop);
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
            catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException or ObjectDisposedException)
            {
                // La aplicación se cerró o dejó de leer: se libera el lugar para otra.
                if (e is UnauthorizedAccessException) Failed?.Invoke(e);
                if (e is not UnauthorizedAccessException && HasClients) continue;
                try
                {
                    await Task.Delay(e is UnauthorizedAccessException ? RetryDelay : TimeSpan.FromMilliseconds(100), stop);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private async Task SendAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        var sentReport = 0;
        byte[]? sentSnapshot = null;
        while (true)
        {
            var state = Volatile.Read(ref _state);
            if (state.Report is not null && state.ReportNumber != sentReport)
            {
                await WriteAsync(pipe, state.Report, stop);
                sentReport = state.ReportNumber;
            }

            if (state.Snapshot is not null && !ReferenceEquals(state.Snapshot, sentSnapshot))
            {
                await WriteAsync(pipe, state.Snapshot, stop);
                sentSnapshot = state.Snapshot;
            }

            await state.Changed.Task.WaitAsync(stop);
        }
    }

    private static async Task WriteAsync(NamedPipeServerStream pipe, byte[] line, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(WriteTimeout);
        await pipe.WriteAsync(line, timeout.Token);
        await pipe.FlushAsync(timeout.Token);
    }

    private void Update(Func<State, State> change)
    {
        TaskCompletionSource changed;
        lock (_gate)
        {
            changed = _state.Changed;
            Volatile.Write(ref _state, change(_state) with { Changed = NewSignal() });
        }

        changed.SetResult();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
