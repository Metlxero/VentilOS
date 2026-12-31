using System.IO.Pipes;
using VentilOS.Core.Hardware;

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

public sealed record FeedState(FeedStatus Status, HardwareReport? Report, HardwareSnapshot? Snapshot);

/// <summary>Recibe las lecturas del servicio y se vuelve a conectar solo.</summary>
public sealed class FeedClient : IDisposable
{
    private readonly string _pipe;
    private readonly TimeSpan _retry;
    private readonly CancellationTokenSource _stop = new();
    private FeedState _state = new(FeedStatus.Connecting, null, null);

    public FeedClient(string pipe = FeedProtocol.PipeName, TimeSpan? retry = null)
    {
        _pipe = pipe;
        _retry = retry ?? TimeSpan.FromSeconds(2);
        _ = Task.Run(RunAsync);
    }

    public FeedState State => Volatile.Read(ref _state);

    public void Dispose() => _stop.Cancel();

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var status = FeedStatus.Unavailable;
            try
            {
                await using var pipe = new NamedPipeClientStream(".", _pipe, PipeDirection.In, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(_retry, _stop.Token);
                // Conectado, pero la primera lectura puede tardar unos segundos.
                Volatile.Write(ref _state, new FeedState(FeedStatus.Connecting, null, null));
                if (!await ReceiveAsync(pipe)) status = FeedStatus.Incompatible;
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException
                                          or InvalidDataException or OperationCanceledException)
            {
                // Se informa como no disponible y se reintenta.
            }

            Volatile.Write(ref _state, new FeedState(status, null, null));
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
    private async Task<bool> ReceiveAsync(Stream pipe)
    {
        var pending = new List<byte>();
        var buffer = new byte[16 * 1024];
        while (true)
        {
            var count = await pipe.ReadAsync(buffer, _stop.Token);
            if (count == 0) return true;
            var start = 0;
            for (var i = 0; i < count; i++)
            {
                if (buffer[i] != (byte)'\n') continue;
                pending.AddRange(buffer.AsSpan(start, i - start));
                start = i + 1;
                var message = FeedProtocol.Read(pending.ToArray());
                pending.Clear();
                if (message.Version != FeedProtocol.Version) return false;
                Accept(message);
            }

            pending.AddRange(buffer.AsSpan(start, count - start));
            if (pending.Count > FeedProtocol.MaximumLine) throw new InvalidDataException("Mensaje demasiado largo.");
        }
    }

    private void Accept(FeedMessage message)
    {
        if (message.Report is { } report) Volatile.Write(ref _state, new FeedState(FeedStatus.Connected, report, null));
        else if (_state.Report is not null) Volatile.Write(ref _state, _state with { Snapshot = message.Snapshot });
    }
}
