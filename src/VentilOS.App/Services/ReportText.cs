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
        text.AppendLine($"{AppInfo.Name} {report.ServiceVersion}, solo lectura");
        text.AppendLine($"Marca: {machine.Manufacturer}");
        text.AppendLine($"Modelo: {machine.Model}");
        text.AppendLine($"Placa: {machine.Board}");
        text.AppendLine($"BIOS: {machine.BiosVersion}");
        text.AppendLine($"Tipo: {machine.FormFactor}");
        text.AppendLine().AppendLine("Sensores");
        foreach (var s in state.Sensors) text.AppendLine($"- {s.Sensor.Name} ({s.Sensor.Kind}): {Value(s.Value)}, {s.Health}");
        text.AppendLine().AppendLine("Ventiladores");
        foreach (var f in state.Fans) text.AppendLine($"- {f.Fan.Name}: {Value(f.Rpm)} RPM, {Value(f.Percent)} %");
        text.AppendLine().AppendLine("Detalles");
        foreach (var note in report.Notes) text.AppendLine($"- {note}");
        return text.ToString();
    }

    private static string Value(double? value) => value is { } v ? v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "sin dato";
}
