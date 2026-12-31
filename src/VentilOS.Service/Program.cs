using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using VentilOS.Service;
using VentilOS.Windows;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("El servicio solo funciona en Windows.");
    return 1;
}

switch (args)
{
    case ["instalar"]: return Run(ServiceSetup.Install);
    case ["quitar"]: return Run(ServiceSetup.Uninstall);
}

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = ServiceSetup.ServiceName);
builder.Services.AddHostedService<SensorWorker>();
builder.Build().Run();
return 0;

static int Run(Action action)
{
    try
    {
        action();
        return 0;
    }
    catch (Exception e)
    {
        Console.Error.WriteLine(e.Message);
        // La aplicación no puede leer esta consola: el detalle queda en el registro de eventos de Windows.
        System.Diagnostics.EventLog.WriteEntry("Application", $"{ServiceSetup.ServiceName}: {e}", System.Diagnostics.EventLogEntryType.Error);
        return 2;
    }
}
