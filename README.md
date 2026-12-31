# VentilOS

Control de ventiladores para Windows 10 y 11, gratuito y de código abierto. **En desarrollo: todavía no controla hardware real.**

Consulta [PLAN-FASE-1.md](PLAN-FASE-1.md) para ver los hallazgos, la seguridad y las fases.

## Estructura

| Carpeta | Contenido |
|---|---|
| `src/VentilOS.Core` | Curvas, perfiles, seguridad, reconocimiento del equipo y configuración |
| `src/VentilOS.App` | Interfaz (Avalonia), en español e inglés |
| `src/VentilOS.Simulator` | Equipos, temperaturas y fallos falsos |
| `tests/VentilOS.Tests` | Pruebas del núcleo |
| `tests/VentilOS.App.Tests` | Pruebas de la interfaz, sin pantalla |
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

Por ahora la aplicación usa equipos simulados; la barra inferior permite cambiar de equipo y provocar fallos. Está **sin probar en Windows y en hardware real**.

Para guardar capturas de cada pantalla, define `VENTILOS_SHOTS` con una carpeta existente antes de `dotnet test`.

## Licencia

GPL-3.0. Consulta [LICENSE](LICENSE). La fuente Figtree se incluye con su licencia [OFL-1.1](src/VentilOS.App/Assets/Fonts/OFL.txt).
