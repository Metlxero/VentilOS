using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using VentilOS.Core.Laptops;
using VentilOS.Windows;

namespace VentilOS.Service;

[SupportedOSPlatform("windows")]
public static class ServiceHost
{
    public static int Run(string[] args)
    {
        switch (args)
        {
            case ["instalar"]: return Try(ServiceSetup.Install);
            case ["quitar"]: return Try(ServiceSetup.Uninstall);
            case [Watchdog.Argument, var pid] when int.TryParse(pid, out var service):
                return Watchdog.Run(Console.In, () => Watchdog.Stop(service), () => Try(Recover));
        }

        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddWindowsService(options => options.ServiceName = ServiceSetup.ServiceName);
        builder.Services.AddSingleton<FanWorker>();
        builder.Services.AddHostedService(services => services.GetRequiredService<FanWorker>());
        if (WindowsServiceHelpers.IsWindowsService()) builder.Services.AddSingleton<IHostLifetime, PowerAwareLifetime>();
        builder.Build().Run();
        return 0;
    }

    private static void Recover()
    {
        using var hardware = new WindowsHardware(FanWorker.Version, [], new CatalogStore(ServiceSetup.CatalogPath).Load());
        hardware.Recover();
    }

    private static int Try(Action action)
    {
        try
        {
            action();
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            // Nadie lee esta consola: el detalle queda en el registro de eventos de Windows.
            EventLog.WriteEntry("Application", $"{ServiceSetup.ServiceName}: {e}", EventLogEntryType.Error);
            return 2;
        }
    }
}
