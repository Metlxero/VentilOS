# VentilOS

Control de ventiladores para Windows 10 y 11, gratuito y de código abierto. **En desarrollo: todavía no controla hardware real.**

Consulta [PLAN-FASE-1.md](PLAN-FASE-1.md) para ver los hallazgos, la seguridad y las fases.

## Estructura

| Carpeta | Contenido |
|---|---|
| `src/VentilOS.Core` | Curvas, perfiles, seguridad, reconocimiento del equipo y configuración |
| `src/VentilOS.Simulator` | Equipos, temperaturas y fallos falsos |
| `tests/VentilOS.Tests` | Pruebas automáticas |
| `tools/VentilOS.Demo` | Demostración en consola con datos simulados |

## Desarrollo

Requiere el SDK de .NET 10.

```bash
dotnet test
```

```bash
dotnet run --project tools/VentilOS.Demo
```

## Licencia

GPL-3.0. Consulta [LICENSE](LICENSE).
