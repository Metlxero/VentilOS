using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using VentilOS.Core;

namespace VentilOS.App.Services;

public enum SetupResult { Done, Declined, Failed }

/// <summary>Lo que la aplicación pide a Windows fuera de su propia ventana.</summary>
public interface IWindowsSetup
{
    /// <summary>Instala o repara el servicio de lectura. Windows pide permiso de administrador.</summary>
    Task<SetupResult> ActivateAsync();
    Task<SetupResult> RemoveAsync();
    bool StartsWithWindows { get; set; }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsSetup : IWindowsSetup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const int DeclinedByUser = 1223;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);

    public Task<SetupResult> ActivateAsync() => RunElevated("instalar");
    public Task<SetupResult> RemoveAsync() => RunElevated("quitar");

    public bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppInfo.Name) as string == Command;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(AppInfo.Name, Command);
            else key.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
        }
    }

    private static string Command => $"\"{Environment.ProcessPath}\" {Program.TrayArgument}";

    private static Task<SetupResult> RunElevated(string action) => Task.Run(async () =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "VentilOS.Service.exe");
        if (!File.Exists(path)) return SetupResult.Failed;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path, action)
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (process is null) return SetupResult.Failed;
            using var limit = new CancellationTokenSource(Limit);
            await process.WaitForExitAsync(limit.Token);
            return process.ExitCode == 0 ? SetupResult.Done : SetupResult.Failed;
        }
        catch (OperationCanceledException)
        {
            return SetupResult.Failed;
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode == DeclinedByUser ? SetupResult.Declined : SetupResult.Failed;
        }
    });
}
