using System.Diagnostics;

namespace VentilOS.Windows;

/// <summary>Otros programas que también mandan en los ventiladores. Dos a la vez se contradicen.</summary>
public static class Conflicts
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FanControl"] = "FanControl",
        ["speedfan"] = "SpeedFan",
        ["ArgusMonitor"] = "Argus Monitor",
        ["ArgusMonitorCTRL"] = "Argus Monitor",
        ["NbfcService"] = "NoteBook FanControl",
        ["NoteBookFanControl"] = "NoteBook FanControl",
        ["MSIAfterburner"] = "MSI Afterburner",
        ["TPFanControl"] = "TPFanControl",
    };

    public static IReadOnlyList<string> Find()
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var process in Process.GetProcesses())
            using (process)
                if (Name(process) is { } name && Known.TryGetValue(name, out var program)) found.Add(program);
        return [.. found];
    }

    private static string? Name(Process process)
    {
        try
        {
            return process.ProcessName;
        }
        catch (InvalidOperationException)
        {
            // Se cerró mientras se consultaba.
            return null;
        }
    }
}
