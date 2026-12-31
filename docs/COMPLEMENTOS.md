# Complementos

Un complemento es un programa aparte. Corre sin privilegios, no habla con el servicio y solo puede pedir un perfil que ya exista. No puede tocar registros ni dar permisos.

1. Crea una carpeta en `%AppData%\VentilOS\Complementos`, por ejemplo `mi-complemento`.
2. Dentro, pon el programa y un `plugin.json`:

```json
{ "name": "Mi complemento", "description": "Qué hace, en una frase", "command": "mi-complemento.exe" }
```

3. En Ajustes, marca el complemento. Si después cambia cualquier archivo de su carpeta, hay que permitirlo otra vez. Por eso no debe guardar datos ahí.

## Qué recibe

Una línea de JSON por la entrada estándar, cada 10 segundos:

```json
{"profile":"balanced","sensors":[{"name":"Procesador","kind":"Temperature","value":61}],"fans":[{"name":"Ventilador","rpm":2450,"percent":48}]}
```

## Qué puede responder

Una línea de JSON por la salida estándar. Se atiende como mucho una cada 5 segundos, y solo si la persona permitió controlar los ventiladores:

```json
{"profile":"silent"}
```

Perfiles: `automatic`, `silent`, `balanced`, `gaming`, `maximum`, o el identificador de uno propio. Al cerrar el programa se cierran los complementos.
