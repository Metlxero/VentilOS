using System.Diagnostics;
using System.Security.Principal;
using System.ServiceProcess;
using System.Runtime.Versioning;
using VentilOS.Core;

namespace VentilOS.Windows;

/// <summary>
/// Instala y quita el servicio. Los archivos se copian a Archivos de programa, donde solo un administrador
/// puede cambiarlos: un servicio con privilegios no debe ejecutarse desde una carpeta que cualquiera modifique.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ServiceSetup
{
    public const string ServiceName = AppInfo.Name;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppInfo.Name);
    private static string Target => Path.Combine(Root, "Servicio");

    public static string CatalogPath => Path.Combine(Root, "Datos", Core.Laptops.LaptopCatalog.FileName);

    /// <summary>Junto al servicio, donde solo un administrador puede escribir: decide sobre los ventiladores.</summary>
    public static string PlanPath => Path.Combine(Root, "Datos", "plan.json");

    public static void Install()
    {
        RequireAdministrator();
        var source = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        Stop();
        // Con el instalador ya está en su carpeta protegida. Desde cualquier otra, se copia.
        var folder = string.Equals(source, Root, StringComparison.OrdinalIgnoreCase) ? source : Target;
        if (!string.Equals(source, folder, StringComparison.OrdinalIgnoreCase)) Copy(source, folder);

        var path = $"\"{Path.Combine(folder, Path.GetFileName(Environment.ProcessPath!))}\"";
        if (Find() is null)
            Sc("create", ServiceName, "binPath=", path, "start=", "auto", "DisplayName=", $"{AppInfo.Name}: ventiladores y sensores");
        else
            Sc("config", ServiceName, "binPath=", path, "start=", "auto");
        Sc("description", ServiceName, "Lee temperaturas y controla los ventiladores que se le permitan. Al detenerse, les devuelve el modo automático.");
        Sc("failure", ServiceName, "reset=", "86400", "actions=", "restart/5000/restart/30000//0");

        using var service = Find() ?? throw new InvalidOperationException("Windows no registró el servicio.");
        service.Start();
        service.WaitForStatus(ServiceControllerStatus.Running, Wait);
    }

    /// <summary>Antes de cambiar los archivos: los ventiladores vuelven a automático y se cierra la aplicación.</summary>
    public static void StopEverything()
    {
        RequireAdministrator();
        CloseApp();
        Stop();
    }

    public static void Uninstall()
    {
        RequireAdministrator();
        CloseApp();
        Stop();
        if (Find() is { } service)
        {
            service.Dispose();
            Sc("delete", ServiceName);
        }

        if (Directory.Exists(Target) && !AppContext.BaseDirectory.StartsWith(Target, StringComparison.OrdinalIgnoreCase))
            Empty(Target);
        if (Directory.Exists(Path.GetDirectoryName(PlanPath))) Empty(Path.GetDirectoryName(PlanPath)!);
    }

    private static void CloseApp()
    {
        if (!EventWaitHandle.TryOpenExisting(AppInfo.QuitSignal, out var quit)) return;
        using (quit) quit.Set();
        var limit = DateTime.UtcNow + Wait;
        while (Mutex.TryOpenExisting(AppInfo.RunningMutex, out var running))
        {
            running.Dispose();
            if (DateTime.UtcNow > limit) throw new System.TimeoutException("La aplicación sigue abierta.");
            Thread.Sleep(200);
        }
    }

    private static ServiceController? Find() =>
        ServiceController.GetServices().FirstOrDefault(s => s.ServiceName.Equals(ServiceName, StringComparison.OrdinalIgnoreCase));

    private static void Stop()
    {
        using var service = Find();
        if (service is null || service.Status == ServiceControllerStatus.Stopped) return;
        if (service.Status != ServiceControllerStatus.StopPending) service.Stop();
        service.WaitForStatus(ServiceControllerStatus.Stopped, Wait);
    }

    private static void Copy(string source, string target)
    {
        // Se vacía antes para no mezclar archivos de dos versiones.
        if (Directory.Exists(target)) Empty(target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    /// <summary>Windows da el servicio por detenido un poco antes de que su proceso suelte los archivos.</summary>
    private static void Empty(string folder)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception e) when (attempt < 20 && (e is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(500);
            }
        }
    }

    private static void Sc(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe")) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"sc {arguments[0]} devolvió {process.ExitCode}.");
    }

    private static void RequireAdministrator()
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            throw new UnauthorizedAccessException("Hace falta permiso de administrador.");
    }
}
