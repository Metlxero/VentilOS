# Cómo publicar una versión

Nada se publica solo. GitHub Actions prepara un borrador y una persona lo firma y lo publica.

1. Sube el número en `Directory.Build.props` y haz commit.
2. Crea la etiqueta: `git tag v0.1.0` y `git push origin v0.1.0`. El flujo "Preparar versión" compila, prueba el instalador en Windows y crea un borrador.
3. Si cambió LibreHardwareMonitorLib o el catálogo, prueba antes en un equipo real: puede cambiar cómo se mueven los ventiladores.
4. Firma el borrador en tu computadora: `tools/paquete/firmar.sh 0.1.0`
5. Revisa el borrador en GitHub y publícalo. Sin las firmas, los programas instalados no verán la versión.

## Cambiar la versión de PawnIO

El instalador descarga una versión fija y comprueba su huella. Para cambiarla, edita juntas `PawnUrl` y `PawnHash` en `tools/paquete/VentilOS.iss`. La huella aparece en la [versión oficial](https://github.com/namazso/PawnIO.Setup/releases) y debe coincidir con la del [catálogo de Microsoft](https://github.com/microsoft/winget-pkgs/tree/master/manifests/n/namazso/PawnIO). No se incluye su archivo en el nuestro: no hay una licencia que lo permita.

## La clave de firma

Está en `~/.ventilos/clave-de-firma.pem` y no debe subirse nunca. Guarda una copia en un lugar seguro. Si se pierde, los programas ya instalados no aceptarán más actualizaciones. Si alguien la roba, podría firmar versiones falsas.

## Actualizar el catálogo de laptops

```bash
dotnet run --project tools/VentilOS.Catalogo -- importar <nbfc-linux>/share/nbfc <AAAAMMDD> "NBFC-Linux, <commit>" src/VentilOS.Core/Laptops/laptops.json
```

```bash
dotnet run --project tools/VentilOS.Catalogo -- pagina docs/COMPATIBILIDAD.md
```

Revisa los cambios antes de aceptarlos: cada línea del archivo es un perfil. Si cambia lo que se escribe en un modelo, el programa vuelve a pedir permiso en ese equipo.
