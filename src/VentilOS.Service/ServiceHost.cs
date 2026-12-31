using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using VentilOS.Core.Laptops;
using VentilOS.Core.Machine;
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
            case ["detener"]: return Try(ServiceSetup.StopEverything);
            case ["reconocer", var file]: return Try(() => Recognize(file));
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

    /// <summary>Para el instalador: qué equipo es y qué se podrá hacer, sin tocar el hardware.</summary>
    private static void Recognize(string file)
    {
        var machine = new WindowsMachine().Detect();
        var support = LaptopCatalog.BuiltIn.ToModels().Evaluate(machine);
        var answer = support.Reason switch
        {
            SupportReason.ExactProfile => WindowsMachine.DriverVersion() is null ? "falta-pawnio" : "control",
            SupportReason.NoDesktopController => "escritorio",
            _ => "lectura",
        };
        File.WriteAllText(file, $"{machine.Manufacturer} {machine.Model}\r\n{answer}\r\n", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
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
