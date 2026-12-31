using VentilOS.Service;

if (OperatingSystem.IsWindows()) return ServiceHost.Run(args);
Console.Error.WriteLine("El servicio solo funciona en Windows.");
return 1;
