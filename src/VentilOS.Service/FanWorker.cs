using System.Runtime.Versioning;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Ipc;
using VentilOS.Core.Laptops;
using VentilOS.Core.Machine;
using VentilOS.Windows;

namespace VentilOS.Service;

/// <summary>Lee el equipo y mueve los ventiladores una vez por segundo, aunque no haya ninguna aplicación abierta.</summary>
[SupportedOSPlatform("windows")]
public sealed class FanWorker(ILogger<FanWorker> log) : BackgroundService
{
    public static readonly string Version = typeof(FanWorker).Assembly.GetName().Version?.ToString(3) ?? "?";

    private readonly PlanStore _store = new(ServiceSetup.PlanPath);
    private readonly CatalogStore _catalogs = new(ServiceSetup.CatalogPath);
    private readonly Lock _gate = new();
    private WindowsHardware? _hardware;
    private ControlSession? _session;
    private FeedServer? _server;
    private bool _suspended;

    /// <summary>Windows avisa de que va a dormir: los ventiladores vuelven al BIOS antes.</summary>
    public void Suspend()
    {
        lock (_gate)
        {
            _suspended = true;
            _session?.Suspend();
        }
    }

    public void Resume()
    {
        lock (_gate)
        {
            _suspended = false;
            _session?.Resume();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var server = _server = new FeedServer(SecurePipe.Create, Execute);
        server.Failed += e => log.LogError(e, "No se pudo abrir el canal con la aplicación.");
        var serving = server.RunAsync(stop);

        // Reconocer el equipo puede tardar: no debe retrasar el arranque de Windows.
        await Task.Yield();
        using var watchdog = new Watchdog.Link();
        var plan = _store.Load();
        using var hardware = _hardware = new WindowsHardware(Version, plan.ControlledFans, _catalogs.Load(), watchdog.Ensure);
        hardware.Detecting += watchdog.Detecting;
        HardwareReport? sent = null;
        var failing = false;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
            {
                watchdog.Alive();
                // La primera lectura siempre se hace: pone a salvo lo que dejara un cierre inesperado.
                if (_suspended || (_session is { IsControlling: false } && !server.HasClients)) continue;
                try
                {
                    var restructured = hardware.Refresh();
                    lock (_gate)
                    {
                        if (restructured || _session is null)
                        {
                            var key = hardware.PlanKey;
                            // Sin PawnIO, o con el chip ocupado, no hay perfil: los permisos guardados esperan sin borrarse.
                            plan = (_session?.Plan is { } current && current.MachineFingerprint == key ? current : _store.Load()).ForMachine(key);
                            _session?.Dispose();
                            _session = new ControlSession(hardware, TimeProvider.System,
                                hardware.Report!.Support.Level == SupportLevel.ControlAvailable, plan, _store.Save);
                            if (_suspended) _session.Suspend();
                        }

                        if (!ReferenceEquals(sent, hardware.Report)) server.Publish(sent = hardware.Report!);
                        _session.Tick();
                        server.Publish(_session.State());
                    }

                    failing = false;
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    if (!failing) log.LogError(e, "Falló la lectura del equipo.");
                    failing = true;
                    // El motor ve que no hay lecturas y devuelve los ventiladores a automático.
                    lock (_gate) _session?.Tick();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Windows pidió detener el servicio.
        }
        finally
        {
            lock (_gate)
            {
                _session?.Dispose();
                _session = null;
            }
        }

        await serving;
    }

    private CommandResult Execute(ControlCommand command)
    {
        lock (_gate)
        {
            if (_session is null || _hardware is null) return CommandResult.NotSupported;
            if (command is UseCatalog update)
            {
                if (_catalogs.Accept(update.Catalog, update.Signature, _hardware.CatalogVersion) is not { } catalog) return CommandResult.NotSupported;
                _hardware.UseCatalog(catalog);
                return CommandResult.Accepted;
            }

            var result = _session.Execute(command);
            _server!.Publish(_session.State());
            return result;
        }
    }
}
