using System.Text;
using VentilOS.Core;
using VentilOS.Core.Control;
using VentilOS.Core.Ipc;

namespace VentilOS.App.Services;

/// <summary>Informe de lo que se pudo leer, para revisar la compatibilidad. No incluye números de serie.</summary>
public static class ReportText
{
    public static string Create(HardwareReport report, EngineState state)
    {
        var text = new StringBuilder();
        var machine = report.Machine;
        text.AppendLine($"{AppInfo.Name} {report.ServiceVersion}");
        text.AppendLine($"Marca: {machine.Manufacturer}");
        text.AppendLine($"Modelo: {machine.Model}");
        text.AppendLine($"Placa: {machine.Board}");
        text.AppendLine($"BIOS: {machine.BiosVersion}");
        text.AppendLine($"Tipo: {machine.FormFactor}");
        text.AppendLine($"Control: {report.Support.Level}, {report.Support.Reason}");
        if (report.Support.Profile is { } profile) text.AppendLine($"Perfil: {profile.Model}, de {profile.Author}, {profile.Source}, {profile.Trust}");
        if (report.NeedsRestart) text.AppendLine("Hay un ventilador al 100 % hasta reiniciar.");
        if (report.Conflicts.Count > 0) text.AppendLine($"Otros programas de ventiladores: {string.Join(", ", report.Conflicts)}");
        text.AppendLine().AppendLine("Sensores");
        foreach (var s in state.Sensors) text.AppendLine($"- {s.Sensor.Name} ({s.Sensor.Kind}): {Value(s.Value)}, {s.Health}");
        text.AppendLine().AppendLine("Ventiladores");
        foreach (var f in state.Fans) text.AppendLine($"- {f.Fan.Name}: {Value(f.Rpm)} RPM, {Value(f.Percent)} %{(f.Mode is { } mode ? $", modo {mode}" : "")}, {f.State}, controlable: {(f.Fan.IsControllable ? "sí" : "no")}");
        text.AppendLine().AppendLine("Detalles");
        foreach (var note in report.Notes) text.AppendLine($"- {note}");
        return text.ToString();
    }

    private static string Value(double? value) => value is { } v ? v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "sin dato";
}
