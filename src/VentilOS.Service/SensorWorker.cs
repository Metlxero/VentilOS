using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VentilOS.Core.Ipc;
using VentilOS.Windows;

namespace VentilOS.Service;

/// <summary>Lee el equipo una vez por segundo mientras haya una aplicación abierta.</summary>
public sealed class SensorWorker(ILogger<SensorWorker> log) : BackgroundService
{
    private static readonly string Version = typeof(SensorWorker).Assembly.GetName().Version?.ToString(3) ?? "?";

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var server = new FeedServer(SecurePipe.Create);
        server.Failed += e => log.LogError(e, "No se pudo abrir el canal con la aplicación.");
        var serving = server.RunAsync(stop);

        // Reconocer el equipo puede tardar: no debe retrasar el arranque de Windows.
        await Task.Yield();
        using var hardware = new WindowsHardware();
        HardwareReport? sent = null;
        var failing = false;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
            {
                if (!server.HasClients) continue;
                try
                {
                    var (report, snapshot) = hardware.Read(Version);
                    if (!Same(sent, report)) server.Publish(sent = report);
                    server.Publish(snapshot);
                    failing = false;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    // Sin lecturas nuevas, la aplicación marca los datos como viejos por su cuenta.
                    if (!failing) log.LogError(e, "Falló la lectura del equipo.");
                    failing = true;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Windows pidió detener el servicio.
        }

        await serving;
    }

    private static bool Same(HardwareReport? a, HardwareReport b) => a is not null
        && a.DriverInstalled == b.DriverInstalled && a.Sensors.SequenceEqual(b.Sensors) && a.Fans.SequenceEqual(b.Fans);
}
