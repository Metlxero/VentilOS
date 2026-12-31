using System.Text;
using VentilOS.Core.Laptops;

namespace VentilOS.Catalogo;

public static class CompatibilityPage
{
    public static string Create(LaptopCatalog catalog)
    {
        var works = catalog.Profiles.Where(p => p is { CanRestore: true, NeedsReview: false }).ToArray();
        var tested = works.Where(p => p.Tested is not null).ToArray();
        var compared = works.Except(tested).Where(p => p.Firmware is not null).ToArray();
        var usable = works.Except(tested).Except(compared).ToArray();
        var rows = tested.Select(p => $"| {p.Model} | Probado con {p.Tested} | Sí, con PawnIO |")
            .Concat(compared.Select(p => $"| {p.Model} | Firmware comparado | Sí, con PawnIO |"));
        var text = new StringBuilder($"""
            # Compatibilidad

            Esta página se genera con `tools/VentilOS.Catalogo`. No la edites a mano.

            - **Probado:** alguien subió, bajó y devolvió el control del ventilador con {Core.AppInfo.Name} en ese equipo.
            - **Reportado por la comunidad:** los datos vienen de {catalog.Source} ({catalog.License}). Otras personas los usan
              con ese programa, pero nadie los ha comprobado todavía con {Core.AppInfo.Name}.
            - **Firmware comparado:** no está en ese catálogo, pero su BIOS usa los mismos registros que un modelo que sí
              está. Nadie lo ha probado todavía. Cómo se hace: [AGREGAR-UNA-LAPTOP.md](AGREGAR-UNA-LAPTOP.md).
            - **Órdenes probadas:** en una laptop real de ese modelo se comprobó que cada modo se pone y se quita. Falta
              confirmarlo usando {Core.AppInfo.Name} completo. Cómo se hizo: [MODOS-DE-LENOVO.md](MODOS-DE-LENOVO.md).
            - **Sin probar:** debería funcionar, pero no hay ningún reporte.

            | Equipo | Estado | Control |
            | --- | --- | --- |
            {string.Join("\n", rows)}
            | Lenovo Yoga 7 14ITL5 | Órdenes probadas, BIOS F5CN64WW | Sí, por modos |
            | Otras laptops Lenovo que digan tener esos mismos modos | Sin probar | Sí, por modos. Cada cambio se deshace si no lo conservas |
            | {usable.Length} modelos de laptop, en la lista de abajo | Reportado por la comunidad | Sí, con PawnIO |
            | PC de escritorio con un chip que reconozca LibreHardwareMonitor | Sin probar | Sí, con PawnIO |
            | Tarjetas gráficas NVIDIA y AMD con control de ventilador | Sin probar | Sí |
            | Cualquier otra computadora con Windows 10 u 11 de 64 bits | Sin probar | No, solo lectura |

            ## Laptops reportadas por la comunidad

            """.ReplaceLineEndings("\n"));
        foreach (var profile in usable.OrderBy(p => p.Model, StringComparer.OrdinalIgnoreCase)) text.Append($"\n- {profile.Model}");
        text.Append("\n\n## Perfiles que no se usan\n\nFalta una forma segura de devolver el control al equipo, o el perfil parece copiado de otro modelo.\n");
        foreach (var profile in catalog.Profiles.Except(works).OrderBy(p => p.Model, StringComparer.OrdinalIgnoreCase))
            text.Append($"\n- {profile.Model}: {(profile.NeedsReview ? "por revisar" : "sin forma segura de deshacer")}");
        return text.Append('\n').ToString();
    }
}
