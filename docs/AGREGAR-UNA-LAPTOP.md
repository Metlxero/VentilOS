# Agregar una laptop

VentilOS controla el ventilador solo si conoce el modelo exacto. Esta página cuenta cómo se agrega uno que falta, con un caso real: la HP ProBook 4430s.

> La 4430s ya se probó en una laptop real. Cada modelo nuevo empieza como "firmware comparado" y solo pasa a "probado" cuando alguien confirma que sube, baja, vuelve a automático y ahí reacciona al calor.

Si tu laptop es Lenovo y cambia de modo con Fn + Q, mira antes [Modos de Lenovo](MODOS-DE-LENOVO.md): no necesita un perfil.

## Por qué no basta con que se parezca

Cada laptop tiene un chip que mueve el ventilador, y cada fabricante guarda la velocidad en un sitio distinto de ese chip. Escribir en el sitio equivocado puede cambiar otra cosa, como la carga de la batería. Por eso un modelo parecido se queda en solo lectura hasta comprobarlo.

## Qué puedes hacer tú

No hace falta saber programar:

1. Instala VentilOS y [PawnIO](https://pawnio.eu).
2. En **Ajustes**, pulsa **Compartir en GitHub**. Revisa el informe y borra lo que no quieras publicar. No lleva números de serie. Si tu laptop todavía no se puede controlar, incluye además el mapa que guarda su firmware, las funciones de ventilador que publica el fabricante y el controlador del disco si no aparece: espera un minuto después de abrir VentilOS para que esté completo.
3. Pégalo en un [reporte de compatibilidad](https://github.com/Metlxero/VentilOS/issues/new?template=compatibilidad.yml).

La línea que empieza por `Firmware:` dice en qué registros guarda tu laptop los datos del ventilador, si usa nombres conocidos. No pruebes valores por tu cuenta.

## Cómo se comprueba un modelo

El BIOS de cada laptop trae una tabla, llamada DSDT, donde el propio fabricante escribe qué hay en cada registro del chip. Windows permite leerla sin cambiar nada. Un modelo se puede agregar si se cumple todo esto:

1. Hay un modelo de la misma marca y generación que ya está en NBFC-Linux.
2. Las dos DSDT ponen los mismos campos del ventilador en los mismos registros.
3. Se sabe cómo devolver el control al equipo.
4. Los valores se copian del modelo conocido. No se inventa ni se ajusta ninguno.

Si alguno falla, el modelo sigue en solo lectura.

## El caso de la HP ProBook 4430s

El modelo conocido es la ProBook 4530s. Se compararon copias públicas de sus tablas: la [de una 4430s](https://github.com/mkodrats/Hackintosh-HP-ProBook-4430s) y la [de una 4530s](https://github.com/ubihazard/probook-4x30s-oc).

- El bloque que describe el chip es idéntico en las dos.
- Las tablas completas miden lo mismo, 146 300 bytes, y solo cambian 14.
- La tabla de la 4430s se llama `167E`, el código de placa de ese modelo.

| Registro | Nombre en el BIOS | Qué se escribe | Cómo se deshace |
|---|---|---|---|
| 34 | `CRZN` | 1: zona del procesador | Se queda en 1 |
| 38 | `TEMP` | 28: temperatura fija, para que el chip no cambie la velocidad | 0 |
| 46 | `FRDC` | Nada, solo se lee | |
| 47 | `FTGC` | De 88 (lento) a 48 (rápido) | 255 |

Las RPM salen de la misma cuenta que hace el BIOS: 245 760 dividido entre el valor del registro 46. Así, 88 son unas 2 800 RPM y 48 son 5 120. El propio BIOS usa 0 y 255 para volver a automático.

Al arrancar, VentilOS lee la tabla de esa laptop y la compara con lo anterior. Si no coincide, no ofrece el control.

### Qué pasó al probarla

Una sola laptop, con BIOS 68SRR F.09 y VentilOS 0.1.1:

| Modo | RPM | Procesador |
|---|---|---|
| Máximo | Subió con claridad | |
| Silencio | Unas 3 200 | De 46 a 48 °C, estable |
| Automático, al terminar | 3 111 | Sin cambios |
| Automático, en la prueba de calor | Hasta 4 165 | De 44 a 79 °C |

La última fila importa: después de soltar el control, el ventilador volvió a acelerar solo con el calor.

Con la laptop fresca, Silencio y Automático suenan casi igual. La diferencia debería notarse cuando se calienta. Falta probar Silencio con trabajo pesado y qué pasa al suspender el equipo.

## Riesgos

- Mientras VentilOS controla el ventilador, el chip cree que el equipo está a 28 °C y no reacciona al calor. Lo vigila el programa, que sube al 100 % si se llega al límite.
- Si el programa se cierra o falla, un segundo proceso devuelve el control al equipo.
- Si Windows se congela por completo, nadie puede devolverlo: la velocidad se queda fija hasta reiniciar.

## Para quien edite el código

Los modelos agregados así están en `tools/VentilOS.Catalogo/propios.json`, con el campo `firmware` que se comprueba en cada equipo. Después de editarlo:

```bash
dotnet run --project tools/VentilOS.Catalogo -- propios <AAAAMMDD> src/VentilOS.Core/Laptops/laptops.json
```

```bash
dotnet run --project tools/VentilOS.Catalogo -- pagina docs/COMPATIBILIDAD.md
```

No subas la DSDT completa de nadie: es código del fabricante. Basta con los nombres y los registros.
