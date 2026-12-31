namespace VentilOS.Core;

public static class AppInfo
{
    /// <summary>Nombre provisional. Es el único lugar donde se define el nombre visible.</summary>
    public const string Name = "VentilOS";

    public const string Repository = "https://github.com/Metlxero/VentilOS";

    /// <summary>Señales entre las copias del programa de una misma sesión de Windows.</summary>
    public const string RunningMutex = @"Local\VentilOS.App", OpenSignal = @"Local\VentilOS.App.Abrir", QuitSignal = @"Local\VentilOS.App.Salir";
}
