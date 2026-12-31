# VentilOS

Control de ventiladores para Windows 10 y 11, gratuito y de código abierto. **En desarrollo: ya lee sensores reales, pero todavía no controla ventiladores.**

Consulta [PLAN-FASE-1.md](PLAN-FASE-1.md) para ver los hallazgos, la seguridad y las fases.

## Estructura

| Carpeta | Contenido |
|---|---|
| `src/VentilOS.Core` | Curvas, perfiles, seguridad, reconocimiento del equipo y configuración |
| `src/VentilOS.App` | Interfaz (Avalonia), en español e inglés |
| `src/VentilOS.Service` | Servicio de Windows que lee los sensores. Es lo único que corre con privilegios |
| `src/VentilOS.Windows` | Lectura de sensores, modelo del equipo e instalación del servicio |
| `src/VentilOS.Simulator` | Equipos, temperaturas y fallos falsos |
| `tests/VentilOS.Tests` | Pruebas del núcleo |
| `tests/VentilOS.App.Tests` | Pruebas de la interfaz, sin pantalla |
| `tools/paquete` | Crea el paquete de prueba para Windows |
| `tools/VentilOS.Demo` | Demostración en consola con datos simulados |

## Desarrollo

Requiere el SDK de .NET 10.

```bash
dotnet test
```

```bash
dotnet run --project src/VentilOS.App
```

```bash
dotnet run --project tools/VentilOS.Demo
```

En Mac, o con `--simulador` en Windows, la aplicación usa equipos simulados; la barra inferior permite cambiar de equipo y provocar fallos. En Windows lee el equipo real. Esa parte está **sin probar en Windows y en hardware real**.

Para crear el paquete de Windows en `artifacts/`:

```bash
./tools/paquete/crear.sh
```

## Cómo se lee el equipo

- El servicio envía las lecturas a la aplicación por un canal local de un solo sentido. No acepta ninguna orden.
- Su código no contiene llamadas para cambiar un ventilador, y una prueba lo comprueba en el archivo compilado.
- La temperatura del procesador necesita [PawnIO](https://pawnio.eu), que se instala aparte. Otra prueba falla si alguna dependencia trae un driver propio.
- Las RPM de las laptops HP salen de la información que publica su propio firmware (WMI). Muchos modelos de consumo no la ofrecen.

Para guardar capturas de cada pantalla, define `VENTILOS_SHOTS` con una carpeta existente antes de `dotnet test`.

## Licencia

GPL-3.0. Consulta [LICENSE](LICENSE). La fuente Figtree se incluye con su licencia [OFL-1.1](src/VentilOS.App/Assets/Fonts/OFL.txt).
