# Modos de Lenovo

Muchas laptops Lenovo cambian entre tres modos con Fn + Q. VentilOS puede elegirlos: Automático, Silencio y Fuerte.

No fijan una velocidad. En los tres, la laptop sigue moviendo el ventilador y cuidando la temperatura. Silencio también puede hacer que el procesador vaya más lento. "Fuerte" no es el ventilador al máximo.

## Cuándo aparecen

Tienen que cumplirse todas:

1. Es una laptop de marca Lenovo.
2. Su firmware trae la función que cambia los modos, llamada `DYTC`.
3. Al preguntarle, la laptop contesta que la función está encendida, que admite los modos y que está en uno de los tres.

Hasta aquí solo se pregunta: no cambia nada. Si algo no coincide, los modos no aparecen.

| Modelo | Qué pasa |
|---|---|
| Yoga 7 14ITL5 | Los tres modos, después de dar permiso |
| Cualquier otra Lenovo que cumpla lo anterior | Aparecen como "sin probar". Cada cambio se deshace en 15 segundos hasta que conserves uno |
| Las demás | No aparece nada |

## Qué se envía

Se usa el controlador de energía que Lenovo instala en Windows. No hace falta PawnIO.

| Modo | Orden |
|---|---|
| Silencio | `0x0013B001` |
| Fuerte | `0x0012B001` |
| Automático | `0x000FB001` |

El programa no puede enviar ninguna otra. Después de cada una vuelve a preguntar en qué modo quedó la laptop.

El significado de los números está en el controlador [ideapad-laptop](https://github.com/torvalds/linux/blob/master/drivers/platform/x86/lenovo/ideapad-laptop.c) de Linux. En la Yoga 7 14ITL5 se comparó además con su propio firmware.

## Qué se probó

En una Yoga 7 14ITL5 con BIOS F5CN64WW, con una prueba aparte y no con el programa completo: Fuerte y Silencio se mantuvieron 45 segundos cada uno, y volvió a Automático. No se midió el ruido ni las RPM, porque esa laptop no las informa.

La Yoga contesta con la revisión 4 de la función. Linux advierte que esa revisión puede no funcionar en algunos modelos, y por eso los demás se muestran como "sin probar".

## Si tienes otra Lenovo

Pruébala y [cuenta cómo te fue](https://github.com/Metlxero/VentilOS/issues/new?template=compatibilidad.yml), funcione o no. El informe de Ajustes trae una línea que empieza por `Modos de Lenovo:`.

## Si pulsas Fn + Q

VentilOS respeta ese cambio y lo recuerda. Al cerrarse el servicio, la laptop vuelve a Automático si el modo estaba a cargo del programa.
