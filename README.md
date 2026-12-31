# VentilOS

Muestra las temperaturas y las RPM de tu computadora con Windows 10 u 11, y te deja elegir cuánto ruido hace el ventilador. Es gratuito y de código abierto.

> **Beta.** El control se ha probado en una HP ProBook 4430s. En una Lenovo Yoga 7 14ITL5 se probaron las órdenes de sus tres modos, pero aún no el programa completo. En los demás equipos solo se ha comprobado con simulaciones. Úsalo bajo tu responsabilidad y [cuenta cómo te fue](https://github.com/Metlxero/VentilOS/issues/new?template=compatibilidad.yml).

## Qué hace

- Temperaturas del procesador, la gráfica, los discos y, si el módulo trae sensor, la RAM.
- RPM de cada ventilador. Si el equipo solo informa porcentaje, muestra el porcentaje.
- Cinco velocidades: Automático, Silencio, Normal, Fuerte y Máximo. En Detalles hay curvas, velocidad fija y "lo más silencioso sin pasar de X grados".
- Historial, prueba de calor para comparar antes y después de limpiar la computadora, avisos, y cambios automáticos por programa, horario o batería.

## En qué computadoras

El programa reconoce la marca y el modelo al instalarse y dice qué se puede hacer.

- **Laptops:** solo controla el modelo exacto que esté en el catálogo. Un modelo parecido no basta. Lista en [docs/COMPATIBILIDAD.md](docs/COMPATIBILIDAD.md). Si falta el tuyo, así se [agrega una laptop](docs/AGREGAR-UNA-LAPTOP.md).
- **Laptops Lenovo con modos (Fn + Q):** Automático, Silencio y Fuerte, sin porcentajes. Solo aparecen si la propia laptop dice que los tiene. En los modelos que nadie ha probado, cada cambio se deshace en 15 segundos hasta que conserves uno. En la Yoga 7 14ITL5 también intenta leer las RPM, con PawnIO. [Cómo funciona](docs/MODOS-DE-LENOVO.md).
- **PC de escritorio:** depende del chip de la placa.
- **Las demás:** temperaturas y RPM, sin control.

Para leer el procesador y controlar ventiladores hace falta [PawnIO](https://pawnio.eu). El instalador ofrece descargarlo de su página oficial e instalarlo en el mismo paso; puedes desmarcarlo. Si VentilOS ya está instalado, te deja reemplazarlo y conservar tus ajustes, o reinstalarlo desde cero. Al quitar VentilOS se conserva, porque otros programas pueden usarlo: se desinstala aparte, en las aplicaciones de Windows.

## Qué protege tu computadora

- Empieza solo leyendo. El control se activa por ventilador, y en laptops te muestra antes qué escribirá, de dónde salió ese dato y cómo se deshace.
- Si el procesador o la gráfica llegan al límite, los ventiladores suben al 100 %, elijas lo que elijas. En las laptops con modos, Silencio se pausa y la laptop decide.
- Si falla un sensor o se cierra el programa, el ventilador vuelve a automático. Un segundo proceso vigila que el servicio siga vivo.
- Un cambio manual se deshace a los 15 segundos si no lo confirmas.
- Nunca toca el BIOS ni el firmware.

**Lo que no puede evitar:** si Windows se congela por completo, el ventilador puede quedarse en su última velocidad hasta reiniciar. En algunas placas de PC, un cierre inesperado deja el ventilador al 100 % hasta reiniciar.

## Instalar

Descarga el archivo que termina en `-instalador.exe` desde [la última versión](https://github.com/Metlxero/VentilOS/releases/latest) y ábrelo. El instalador no tiene firma digital de pago, así que Windows puede decir que no reconoce al autor. No desactives el antivirus ni agregues exclusiones: si lo bloquea, no lo instales y avisa.

## Privacidad

No hay telemetría. Una vez al día consulta en GitHub si hay una versión nueva, y se puede apagar en Ajustes. "Compartir en GitHub" copia el informe para que tú lo pegues, lo revises y decidas si lo envías.

## Consola

```text
ventilos estado
ventilos estado --json
ventilos equipo
ventilos perfil silencio
```

Está en la carpeta de instalación y respeta los permisos que diste en el programa.

## Desarrollo

Requiere el SDK de .NET 10. Fuera de Windows, o con `--simulador`, usa equipos simulados.

```bash
dotnet test VentilOS.slnx
```

```bash
dotnet run --project src/VentilOS.App
```

| Carpeta | Contenido |
|---|---|
| `src/VentilOS.Core` | Curvas, seguridad, catálogo de laptops, protocolo y configuración |
| `src/VentilOS.App` | Interfaz (Avalonia), en español e inglés |
| `src/VentilOS.Service` | Servicio de Windows. Es lo único que corre con privilegios |
| `src/VentilOS.Windows` | Sensores, ventiladores y modelo del equipo |
| `src/VentilOS.Cli` | Órdenes de consola |
| `src/VentilOS.Simulator` | Equipos, temperaturas y fallos simulados |
| `tools/VentilOS.Catalogo` | Convierte los perfiles de laptops y firma versiones |
| `tools/paquete` | Instalador y su prueba en Windows |

Más detalles: [complementos](docs/COMPLEMENTOS.md), [cómo publicar](docs/PUBLICAR.md) y [plan original](PLAN-FASE-1.md).

## Licencia y créditos

GPL-3.0. Consulta [LICENSE](LICENSE).

Los perfiles de laptops vienen de [NBFC-Linux](https://github.com/nbfc-linux/nbfc-linux) y de NoteBook FanControl, de Stefan Hirschmann y colaboradores, también GPL-3.0. Cada perfil conserva el nombre de su autor. Los modos de Lenovo se documentaron a partir del controlador [ideapad-laptop](https://github.com/torvalds/linux/blob/master/drivers/platform/x86/lenovo/ideapad-laptop.c) de Linux y de [OpenLenovoSettings](https://github.com/dantmnf/OpenLenovoSettings), y sus RPM a partir de [yogafan](https://docs.kernel.org/hwmon/yogafan.html), sin copiar su código. Los sensores se leen con [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). La lista completa está en [LICENCIAS.txt](tools/paquete/LICENCIAS.txt).
