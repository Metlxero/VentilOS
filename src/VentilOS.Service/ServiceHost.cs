using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using VentilOS.Core.Laptops;
using VentilOS.Core.Machine;
using VentilOS.Core.Safety;
using VentilOS.Windows;

namespace VentilOS.Service;

[SupportedOSPlatform("windows")]
public static class ServiceHost
{
    public static int Run(string[] args)
    {
        switch (args)
        {
            case ["instalar"]: return TryLimited(ServiceSetup.Install);
            case ["quitar"]: return TryLimited(ServiceSetup.Uninstall);
            case ["detener"]: return TryLimited(ServiceSetup.StopEverything);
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
            _ when LenovoModes.IsTestedModel(machine) => "control",
            _ => "lectura",
        };
        File.WriteAllText(file, $"{machine.Manufacturer} {machine.Model}\r\n{answer}\r\n", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static void Recover()
    {
        using var hardware = new WindowsHardware(FanWorker.Version, [], new CatalogStore(ServiceSetup.CatalogPath).Load());
        hardware.Recover();
    }

    /// <summary>Menos que lo que esperan el instalador y la aplicación, para que el motivo quede anotado.</summary>
    private static readonly TimeSpan SetupLimit = TimeSpan.FromSeconds(75);

    /// <summary>Instalar no puede quedarse esperando para siempre: ocuparía los archivos y nadie sabría por qué.</summary>
    private static int TryLimited(Action action) => Try(() =>
    {
        if (TimeLimit.Run(action, SetupLimit)) return;
        var message = $"{ServiceSetup.ServiceName}: se acabó el tiempo en el paso \"{ServiceSetup.Step}\".";
        TimeLimit.Run(() => EventLog.WriteEntry("Application", message, EventLogEntryType.Error), TimeSpan.FromSeconds(5));
        Process.GetCurrentProcess().Kill();
    });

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
