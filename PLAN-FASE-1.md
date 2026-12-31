# VentilOS: hallazgos y plan (fase 1)

Investigación del 31 de diciembre de 2026. Plan aprobado el mismo día. Las fases 2 y 3 están terminadas. La fase 4 está programada y a la espera de probarse en la HP.

## Resumen

- **Se puede construir** con las herramientas que pediste, todas gratuitas y compatibles con GPL-3.0.
- **La librería de laptops que mencionaste existe**: es NBFC. La rama activa, NBFC-Linux, trae 327 perfiles por modelo, 105 de ellos de HP.
- **Hay una vía firmada para llegar al chip del ventilador** en laptops: el módulo `LpcACPIEC` de PawnIO. No hace falta WinRing0.
- **No existe un método que sirva para todas las laptops.** Las que no tengan perfil ni método del fabricante mostrarán temperaturas, pero no control.
- **Tu HP puede ser compatible o no según el modelo exacto**, que todavía no conozco.

## Lo que pediste por voz y dónde queda

| Pedido | Cómo queda en el plan |
|---|---|
| Temperatura de cada sensor | Lista completa de sensores, con nombre, valor actual, mínimo y máximo |
| Procesador | Paquete y cada núcleo |
| Disco | Cada HDD, SSD o NVMe que informe su temperatura |
| RAM | Solo si el módulo tiene sensor. Si no, dirá "Este módulo no informa temperatura" |
| Revoluciones por minuto (RPM) | Dato principal de cada ventilador. Si el equipo solo da porcentaje, se indica y no se inventan RPM |
| Bajar, poner al mínimo o al máximo | Botones Mínimo seguro, Automático y Máximo, más un control deslizante |
| Reconocer el modelo de laptop, también al instalar | Detección de fabricante, modelo, placa y BIOS, y búsqueda en el catálogo |
| La mayoría de laptops posible | Varios métodos por marca, descritos en "Cobertura de laptops" |
| Más control sin afectar la computadora | Regla "Máximo control con el menor riesgo": sin tocar BIOS ni firmware |

"Mínimo seguro" es la velocidad más baja que no detiene el ventilador. Si el procesador se calienta, la protección térmica sube la velocidad aunque hayas elegido el mínimo.

## Hallazgos

### Sensores y control en PC

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) lee placas, procesadores, GPU y discos. Su última versión estable es la 0.9.6, del 14 de febrero de 2026.
- Permite fijar la velocidad de un ventilador (`SetSoftware`) y devolverla al BIOS (`SetDefault`). Es lo que necesita la regla de restaurar el control al cerrar.
- Reconoce los Intel de segunda generación (Sandy Bridge), como el de tu HP, incluida la temperatura por núcleo ([IntelCpu.cs](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LibreHardwareMonitorLib/Hardware/Cpu/IntelCpu.cs)).
- **Cuidado con la próxima versión.** Las compilaciones previas de la 0.9.7 añaden otro driver, [HAWK](https://github.com/Blacktempel/BlackSharp.Driver), que aparece como primera opción en su código. Propongo fijar la 0.9.6. Al actualizar, habría que elegir PawnIO de forma explícita y probarlo.

### Temperatura de la RAM

- La lectura usa el bus SMBus. La librería que emplea LibreHardwareMonitor declara soporte para DDR3, DDR4 y DDR5 ([RAMSPDToolkit](https://github.com/Blacktempel/RAMSPDToolkit)).
- En DDR3, el sensor existe en [muchos módulos de portátiles y servidores](https://docs.kernel.org/hwmon/jc42.html), pero no en todos. En tu HP solo se sabrá al probar.

### Driver PawnIO

- [PawnIO](https://github.com/namazso/PawnIO) es GPL-2.0 o posterior, con una excepción para programas que solo se comunican con él por su interfaz de dispositivo. Es nuestro caso.
- El instalador oficial es la versión [2.2.0](https://github.com/namazso/PawnIO.Setup/releases). Ese repositorio **no declara licencia**, así que no puedo confirmar que se pueda redistribuir el `.exe`. Propongo guiar al usuario al instalador oficial y consultar al autor.
- Los [módulos firmados](https://github.com/namazso/PawnIO.Modules) son LGPL-2.1. Los útiles para laptops son `LpcACPIEC` (genérico), `DellSMM` y `LpcThinkpadEC`.

### NBFC y NBFC-Linux

- [NBFC](https://github.com/hirschmann/nbfc) y [NBFC-Linux](https://github.com/nbfc-linux/nbfc-linux) son GPL-3.0. Podemos importar sus perfiles si nuestro programa también es GPL-3.0 y conservamos los créditos de cada autor.
- Conté 327 perfiles en NBFC-Linux:

| Marca | Perfiles |
|---|---|
| HP | 105 |
| Acer | 78 |
| ASUS | 55 |
| Lenovo | 42 |
| Packard Bell | 9 |
| Sony | 8 |
| Dell | 4 |
| Otras | 26 |

- 246 perfiles indican cómo devolver el control en todos sus ventiladores. **Solo esos serían candidatos a control.** El resto quedaría en solo lectura.
- 11 perfiles usan métodos ACPI. Windows no ofrece una vía general para llamarlos desde un programa normal, así que no los incluiría al principio.
- Los perfiles los aporta la comunidad. Que un modelo esté en la lista no garantiza que funcione. También hay inconsistencias: el archivo de la ProBook 6560b declara por dentro el modelo 6460b. El importador detectará esos casos y los dejará en solo lectura hasta revisarlos.

## Cobertura de laptops

El programa detecta el equipo y prueba estos métodos en orden. Se queda con el primero que el equipo admita de verdad:

1. **Método del fabricante.** Dell mediante `DellSMM` y ThinkPad mediante `LpcThinkpadEC`. Para HP, ASUS, MSI y otros Lenovo hay que estudiar sus interfaces WMI marca por marca. La documentación del kernel de Linux sirve de referencia.
2. **Perfil NBFC del modelo exacto**, mediante `LpcACPIEC`.
3. **Solo lectura**, con temperaturas y planes de energía de Windows para bajar calor y ruido.

Si existe un perfil parecido, el programa puede informarlo, pero nunca lo activa solo. Es la regla de tu prompt, y conviene mantenerla: un registro equivocado puede afectar a la batería o al equipo ([advertencia de NBFC-Linux](https://nbfc-linux.github.io/creating-config/)).

### Máximo control con el menor riesgo

Regla del proyecto, según lo que pediste:

- **Nunca se modifica la BIOS ni el firmware.** Tampoco se quitan bloqueos de fábrica reprogramando chips.
- **Primero el método del fabricante.** El acceso directo al chip solo se usa cuando no hay otro y existe un perfil del modelo exacto.
- **Solo se escriben los registros del ventilador** que indica el perfil. Los demás, incluidos los de batería, quedan bloqueados.
- **Antes de activar el control** se comprueba en modo lectura que los valores del perfil cambian de forma coherente.
- **El primer cambio es hacia más velocidad**, nunca hacia menos. Se revierte solo si no lo confirmas en 15 segundos.
- **Una vez comprobado**, tienes todo el rango seguro: mínimo, máximo, velocidad fija y curvas.

Según NBFC-Linux, en la mayoría de los casos un chip mal configurado vuelve a su estado normal al reiniciar por completo. No es una garantía para todos los modelos.

### Reconocimiento al instalar

El instalador detectará el equipo y mostrará una de estas respuestas antes de terminar:

- **Control disponible:** marca, modelo y método que se usará. El control sigue apagado hasta que lo actives por ventilador.
- **Solo lectura:** el motivo en lenguaje simple y, si existen, los nombres de modelos parecidos del catálogo.

El programa repite la detección en el primer arranque y cada vez que inicia el servicio. Si el disco o la configuración pasan a otro equipo, se retiran los permisos de control. No se guardan números de serie.

La lógica ya está hecha y probada (fase 2). La lectura real de Windows llega en la fase 4, el catálogo completo en la fase 6 y la pantalla del instalador en la fase 7.

## Tu laptop HP

**Lo que debería funcionar**
- Temperatura del procesador y sus núcleos, con PawnIO instalado.
- Temperatura del disco, si el disco la informa.

**Lo que depende del modelo**
- **Control del ventilador.** Hay perfiles para varias HP de esa época: ProBook 4530s, 5330m, 6460b y 6560b; EliteBook 2560p, 2760p, 8560p, 8560w y 8760w; y algunas Pavilion dv6.
- **RPM reales.** Las HP de línea empresarial pueden [publicarlas por WMI](https://docs.kernel.org/hwmon/hp-wmi-sensors.html), sin driver. En las de consumo no está asegurado.
- **Temperatura de la RAM**, por lo explicado arriba.

Los perfiles que revisé de ProBook y EliteBook guardan un valor inverso, que no son RPM. Además cambia según el modelo: en la 8560p va de 88 (mínimo) a 48 (máximo), y en la 8760w, de 134 a 64. Por eso no se puede usar un perfil parecido. En esas laptops, las RPM tendrían que venir de WMI.

**Qué necesito de esa laptop.** Abre PowerShell y pega esto. Solo lee información:

```powershell
Get-CimInstance Win32_ComputerSystem | Select-Object Manufacturer, Model
Get-CimInstance Win32_BaseBoard | Select-Object Product, Version
Get-CimInstance Win32_BIOS | Select-Object SMBIOSBIOSVersion
```

## Dependencias y licencias

| Componente | Versión | Licencia | Uso |
|---|---|---|---|
| [.NET](https://dotnet.microsoft.com/platform/support/policy/dotnet-core) | 10.0 LTS (10.0.16) | MIT | Base. Soporte hasta el 14/11/2028 |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia) | 12.2.2 | MIT | Interfaz |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | 8.4.2 | MIT | Enlace entre pantallas y lógica |
| [Figtree](https://github.com/erikdkennedy/figtree) | Incluida | OFL-1.1 | Fuente de la interfaz |
| [LibreHardwareMonitorLib](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6) | 0.9.6 | MPL-2.0 | Sensores y control en PC |
| System.Management | 10.0.16 | MIT | Modelo del equipo y sensores HP por WMI |
| Microsoft.Extensions.Hosting.WindowsServices | 10.0.16 | MIT | Servicio de Windows |
| System.ServiceProcess.ServiceController | 10.0.16 | MIT | Instalar y quitar el servicio |
| RAMSPDToolkit-NDD | 1.4.2 | MPL-2.0 | RAM (dependencia de la anterior) |
| DiskInfoToolkit | 1.1.2 | MPL-2.0 | Discos (dependencia de la anterior) |
| HidSharp | 2.6.4 | Apache-2.0 | Dependencia de la anterior |
| PawnIO | Instalador 2.2.0 | GPL-2.0 o posterior | Driver, instalado aparte |
| PawnIO.Modules | 0.2.12 | LGPL-2.1 | Acceso firmado al hardware |
| Perfiles de NBFC-Linux | 1.3.0 | GPL-3.0 | Catálogo de laptops |

**Conclusión: GPL-3.0 es adecuada**, y es necesaria si importamos los perfiles de NBFC. Es mi lectura de las licencias, no una opinión legal.

**Sobre WinRing0:** el código de RAMSPDToolkit-NDD menciona ese nombre como opción, pero no encontré referencias a archivos de driver (`.sys`) dentro del paquete. LibreHardwareMonitor 0.9.6 usa su propia conexión con PawnIO. Una prueba automática falla si alguna dependencia trae un archivo de driver.

## Arquitectura

```text
App (sin privilegios)                 Servicio de Windows (con privilegios)
  Panel, curvas, bandeja  <-- pipe -->  Valida órdenes y aplica seguridad
                                          |
                                        Core: curvas, perfiles, reglas
                                          |
                                        IHardwareProvider
                                          |- PC (LibreHardwareMonitor)
                                          |- GPU
                                          |- Laptop (fabricante o catálogo)
                                          |- Simulador
Watchdog (proceso aparte)  <-- latido --  Servicio
```

- La app envía órdenes como "ventilador 1 al 40 %". Nunca envía registros ni direcciones.
- `LpcACPIEC` permite escribir en cualquier registro del chip. Por eso el servicio solo aceptará los registros del perfil activo, con sus límites.
- En tu Mac, la app funciona con el simulador dentro del mismo proceso.

### Estado en la fase 4

El canal va solo del servicio a la app: el servicio no lee nada de lo que se le envíe. Solo pueden abrirlo las personas con sesión en el equipo, no desde la red. El servicio se copia a Archivos de programa, donde hace falta ser administrador para cambiarlo, y solo lee sensores mientras la app está abierta. Las órdenes, el motor de seguridad dentro del servicio y el watchdog llegan en la fase 5.

## Seguridad: qué protege y qué no

| Situación | Qué ocurre |
|---|---|
| Cierre normal, desinstalación o suspensión | El servicio devuelve el control al BIOS |
| El servicio falla o se congela | El watchdog detecta que no hay latido y restaura el control |
| Sensor perdido, congelado o imposible | Modo seguro: control al BIOS, o 100 % si no es posible |
| Temperatura crítica | 100 % sin importar el perfil |
| Mueren a la vez el servicio y el watchdog | **Sin protección del programa.** El ventilador puede quedarse en la última velocidad |
| Pantalla azul o congelamiento total | **Sin protección del programa** hasta reiniciar |

Para los dos últimos casos quedan las protecciones propias del procesador y del firmware. Además, el programa no permitirá dejar fija una velocidad por debajo del mínimo seguro.

## Riesgos

| Riesgo | Respuesta |
|---|---|
| Tu HP no tiene perfil o el perfil falla | Queda en solo lectura. El control se desarrolla con el simulador |
| Windows y el programa usan el chip a la vez | Bloqueo compartido `Access_EC`, reintentos y pocas lecturas. No elimina el riesgo, porque Windows no usa ese bloqueo |
| No hay PC de escritorio para probar | Se marca "sin probar en hardware real" |
| Una actualización cambia de driver | Versión fija y aprobación manual |
| El instalador sin firma activa SmartScreen | Se explica en el README. Un certificado de firma suele ser de pago |

## Fases y qué podrás probar

| Fase | Resultado | Dónde lo pruebas |
|---|---|---|
| 2 | Core, simulador y pruebas | Mac |
| 3 | Interfaz completa con datos simulados | Mac |
| 4 | Temperaturas y RPM reales en solo lectura, inicio con Windows y consumo medido en la HP | HP |
| 5 | Control en PC y protecciones | Simulador |
| 6 | Catálogo y control en laptops | HP, con tu permiso antes de escribir |
| 7 | Instalador y beta | HP |
| 8 | Funciones avanzadas | Mac y HP |

Las temperaturas de cada sensor, disco, procesador y RAM entran en las fases 2 y 3 con datos simulados, y en la fase 4 con datos reales.

## Decisiones

Aprobadas con el plan.

| Decisión | Propuesta |
|---|---|
| Licencia | GPL-3.0 |
| Versión de LibreHardwareMonitor | 0.9.6 estable |
| Instalador de PawnIO | Guiar al oficial, sin incluirlo |
| Perfiles que no indican cómo devolver el control | Solo lectura |
| Actualización de lecturas | Cada segundo, y los discos cada 30 segundos |
| Herramienta que falta en tu Mac | Instalar el SDK de .NET 10 con Homebrew |
| Commits | Repositorio Git local, sin publicar |

## Estado de las fases 5 a 8

Hechas con el simulador y con pruebas automáticas. **Sin probar en hardware real.**

- **Fase 5:** control en PC y tarjetas gráficas, un proceso que vigila al servicio y una prueba de cada ventilador antes de poder bajarlo.
- **Fase 6:** 315 perfiles de NBFC-Linux convertidos. Se pueden usar 244; el resto queda en solo lectura porque no indica cómo devolver el control o parece copiado de otro modelo. Doce más quedaron fuera porque necesitan métodos ACPI o Lua.
- **Fase 7:** instalador que reconoce el modelo, desinstalador, avisos de versión nueva y catálogo con firma.
- **Fase 8:** cambios automáticos, historial, CSV, prueba de calor, indicios de mantenimiento, avisos, atajos, ventana flotante, consola y complementos.

Diferencias con el plan:

- Los métodos propios de Dell y ThinkPad no están incluidos: no se pudieron verificar. Esos equipos usan el catálogo si su modelo aparece.
- PawnIO no publica una licencia que permita redistribuir su instalador. El de VentilOS lo descarga de la página oficial, si se deja marcada la casilla.

## Sin verificar todavía

- Silencio con trabajo pesado y el control después de suspender en la HP ProBook 4430s. Lo demás ya funcionó.
- Control en cualquier otro equipo real, PC o laptop.
- Métodos WMI de cada fabricante y qué modelos cubren.
- Consumo de CPU y RAM del programa: se medirá en tu HP.
