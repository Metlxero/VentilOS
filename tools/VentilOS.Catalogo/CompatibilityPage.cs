using System.Text;
using VentilOS.Core.Laptops;

namespace VentilOS.Catalogo;

public static class CompatibilityPage
{
    public static string Create(LaptopCatalog catalog)
    {
        var works = catalog.Profiles.Where(p => p is { CanRestore: true, NeedsReview: false }).ToArray();
        var compared = works.Where(p => p.Firmware is not null).ToArray();
        var usable = works.Except(compared).ToArray();
        var text = new StringBuilder($"""
            # Compatibilidad

            Esta página se genera con `tools/VentilOS.Catalogo`. No la edites a mano.

            - **Probado:** alguien del proyecto lo comprobó con {Core.AppInfo.Name} en ese equipo.
            - **Reportado por la comunidad:** los datos vienen de {catalog.Source} ({catalog.License}). Otras personas los usan
              con ese programa, pero nadie los ha comprobado todavía con {Core.AppInfo.Name}.
            - **Firmware comparado:** no está en ese catálogo, pero su BIOS usa los mismos registros que un modelo que sí
              está. Nadie lo ha probado todavía. Cómo se hace: [AGREGAR-UNA-LAPTOP.md](AGREGAR-UNA-LAPTOP.md).
            - **Sin probar:** debería funcionar, pero no hay ningún reporte.

            | Equipo | Estado | Control |
            | --- | --- | --- |
            | Ninguno todavía | Probado | |
            | {usable.Length} modelos de laptop, en la lista de abajo | Reportado por la comunidad | Sí, con PawnIO |
            | {string.Join(", ", compared.Select(p => p.Model))} | Firmware comparado | Sí, con PawnIO |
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
