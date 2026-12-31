using System.Runtime.Versioning;
using System.ServiceProcess;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace VentilOS.Service;

/// <summary>El servicio de siempre, que además escucha cuándo el equipo se duerme y despierta.</summary>
[SupportedOSPlatform("windows")]
public sealed class PowerAwareLifetime : WindowsServiceLifetime
{
    private readonly FanWorker _worker;

    public PowerAwareLifetime(IHostEnvironment environment, IHostApplicationLifetime lifetime, ILoggerFactory loggers,
        IOptions<HostOptions> options, IOptions<WindowsServiceLifetimeOptions> service, FanWorker worker)
        : base(environment, lifetime, loggers, options, service)
    {
        _worker = worker;
        CanHandlePowerEvent = true;
    }

    protected override bool OnPowerEvent(PowerBroadcastStatus status)
    {
        if (status == PowerBroadcastStatus.Suspend) _worker.Suspend();
        else if (status is PowerBroadcastStatus.ResumeAutomatic or PowerBroadcastStatus.ResumeSuspend) _worker.Resume();
        return base.OnPowerEvent(status);
    }
}
