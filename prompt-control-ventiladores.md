Quiero que construyas un programa gratuito y de código abierto para controlar los ventiladores en Windows 10 y 11. La idea nace de Macs Fan Control: algo muy simple de entender, pero con muchas más opciones que las alternativas de Windows, incluido FanControl de Rem0o. Usa "VentilOS" como nombre provisional y déjalo en una sola constante para poder cambiarlo.

Háblame en español. La interfaz va en español e inglés.

## Cómo trabajar

1. Primero investiga y preséntame un plan. No escribas código hasta que yo lo apruebe.
2. Verifica en los repositorios oficiales la versión, la API y la licencia actuales de cada dependencia. No confíes en tu memoria.
3. Trabaja por fases. Al terminar cada una: compila, corre las pruebas, haz commit y dime qué puedo probar yo.
4. No inventes direcciones de registros, comandos ni compatibilidad de hardware. Si algo no se puede verificar, dilo y déjalo en solo lectura.
5. No copies código, nombre, iconos ni diseño de FanControl (es de código cerrado) ni de Macs Fan Control.

## Mis equipos

- MacBook Pro M1: solo para desarrollar, con hardware simulado. No es un equipo de destino.
- Laptop HP de alrededor de 2011, Intel Core i5 de segunda generación, 12 GB de RAM, con Windows 11: es mi equipo de prueba real.
- No tengo PC de escritorio para probar. Todo lo de escritorio debe probarse con el simulador y marcarse como "sin probar en hardware real" hasta que alguien lo confirme.

## Tecnología

- C# con la versión LTS vigente de .NET.
- Interfaz en Avalonia, para poder abrirla en mi Mac durante el desarrollo, con datos simulados. Si encuentras una razón fuerte para usar otra cosa, explícamela en el plan.
- LibreHardwareMonitorLib (NuGet) como fuente principal de sensores y control en PC de escritorio.
- Driver PawnIO. Está prohibido usar WinRing0 o cualquier driver que Windows Defender marque como vulnerable. Nunca pidas al usuario que desactive Defender ni que agregue exclusiones.
- Revisa si se puede redistribuir el instalador de PawnIO. Si no se puede, guía al usuario al instalador oficial.
- Licencia sugerida: GPL-3.0. Confirma que sea compatible con todas las dependencias.

## Arquitectura

Separa el proyecto en estas partes:

- **Core**: curvas, reglas, perfiles y seguridad. Sin depender de Windows ni de la interfaz.
- **Hardware**: una interfaz común (`IHardwareProvider`) con proveedores intercambiables: LibreHardwareMonitor, laptops, GPU y simulador.
- **Servicio de Windows**: el único componente con privilegios. Lee sensores y mueve ventiladores, aunque la interfaz esté cerrada.
- **App**: interfaz sin privilegios de administrador, que habla con el servicio por named pipes con permisos restringidos. El servicio valida todo lo que recibe y jamás acepta escrituras arbitrarias a registros.
- **Simulador**: ventiladores, temperaturas y fallos falsos, para desarrollar y probar sin riesgo.

## El hardware es diferente en cada equipo

Este es el punto más importante del diseño. No asumas que lo que funciona en un equipo funciona en otro.

- Una PC de escritorio y una laptop controlan sus ventiladores de formas distintas, y también cambia entre marcas y modelos. Cada tipo lleva su propio proveedor de hardware, sus propios límites y sus propias pruebas.
- Lo que se comparte es la interfaz, las curvas, los perfiles y las reglas de seguridad. Lo que toca el hardware va siempre separado.
- Detecta el equipo exacto (fabricante, modelo, placa y chip) antes de ofrecer cualquier control, y muestra solo las opciones que ese equipo permite de verdad.

## Alcance: solo Windows

El producto es exclusivamente para Windows 10 y 11. No controles ventiladores de Mac, no leas sus sensores y no publiques una versión para macOS: ahí ya existe Macs Fan Control. Mi MacBook es solo una herramienta de desarrollo, para programar y abrir la interfaz con el simulador.

## Un solo programa, dos modos

En el primer arranque detecta si el equipo es PC o laptop, propone el modo y me deja cambiarlo.

**Modo PC**
- Control mediante LibreHardwareMonitor para la placa, y las API de NVIDIA y AMD para la GPU cuando sean compatibles.
- Asistente que mueve cada ventilador por separado para identificarlo, ponerle nombre y calibrarlo: PWM mínimo de arranque, PWM de parada y RPM máximas.
- Las bombas de refrigeración líquida se marcan aparte y nunca se detienen.

**Modo laptop**
- La mayoría de laptops no tiene una forma estándar de controlar ventiladores. Usa un catálogo de perfiles por modelo exacto.
- Estudia el formato de NoteBook FanControl (NBFC) y NBFC-Linux. Verifica si su licencia permite importar los perfiles y conserva los créditos.
- Investiga si PawnIO tiene un módulo firmado para acceder al Embedded Controller. Si no existe una vía segura, el modo laptop queda en solo lectura para esos equipos.
- Investiga también métodos por fabricante (WMI o ACPI en Dell, Lenovo, ASUS, HP, etc.).
- Aplica un perfil solo si coincide el modelo exacto. Nunca pruebes un perfil "parecido" de forma automática.
- Si el equipo no es compatible, dilo con claridad, muestra las temperaturas y ofrece alternativas que sí funcionen, como los planes de energía.

## Seguridad térmica (lo más importante)

- Al cerrar, fallar, desinstalar o suspender, devuelve el control al BIOS o firmware.
- Watchdog independiente: si el servicio deja de responder, se restaura el control automático. Explica en el plan qué pasa si el proceso muere de golpe y qué límites tiene esa protección.
- Si un sensor desaparece, se congela o da valores imposibles, pasa a modo seguro.
- Temperatura crítica configurable dentro de límites seguros: al alcanzarla, ventiladores al 100 % sin importar el perfil.
- Si un ventilador debería girar y marca 0 RPM, alerta.
- Un cambio manual nuevo se revierte solo si no lo confirmo en 15 segundos.
- Solo lectura por defecto. El control se activa por ventilador, con consentimiento.
- Detecta otros programas que controlen ventiladores al mismo tiempo y avisa del conflicto.

## Funciones de la primera versión

- Panel con temperaturas, RPM, porcentaje, uso y consumo en tiempo real.
- Por ventilador: automático, velocidad fija o curva según sensor.
- Editor visual de curvas, arrastrando puntos, con histéresis y velocidad de subida y bajada.
- Curvas que mezclan sensores: máximo, promedio o ponderado.
- Perfiles Silencio, Equilibrado, Juego y Máximo, más los personalizados.
- Icono en la bandeja con temperatura y cambio rápido de perfil.
- Inicio con Windows.
- Importar, exportar y respaldar la configuración.
- Tema claro y oscuro.

## Funciones de versiones posteriores

- Cambio automático de perfil por programa o juego abierto, horario, o batería/corriente.
- Ajuste por ruido: elegir "lo más silencioso posible sin pasar de X grados".
- Prueba térmica antes y después, con comparación de curvas.
- Historial y gráficas, con exportación a CSV.
- Diagnóstico en lenguaje simple: posible polvo, pasta térmica vieja o ventilador desgastado, siempre como posibilidad y no como certeza.
- Alertas de temperatura, atajos de teclado y overlay ligero.
- Línea de comandos.
- Sistema de plugins aislados del servicio privilegiado.
- Reporte de compatibilidad que el usuario revisa y decide enviar por GitHub. Sin telemetría.

## Actualizaciones y catálogo

- Dependabot vigila las nuevas versiones de LibreHardwareMonitorLib y abre un pull request.
- GitHub Actions compila y corre todas las pruebas. Yo apruebo antes de publicar, porque una actualización de hardware puede afectar ventiladores reales.
- La app avisa cuando hay versión nueva en GitHub Releases y verifica la integridad antes de instalarla.
- El catálogo de laptops se actualiza aparte del programa, firmado y con validación de esquema. Un perfil nuevo nunca se activa solo.
- Página de compatibilidad con tres estados: probado, reportado por la comunidad y sin probar.

## Diseño

- Que alguien sin conocimientos técnicos entienda la pantalla principal de inmediato. Lo avanzado va en un modo aparte.
- Identidad propia, sobria y legible. Nada de estética "gamer", degradados morados, brillos ni emojis como iconos.
- Accesible con teclado y lector de pantalla.
- Ligero: mide CPU y RAM en reposo en mi laptop HP y muéstrame los resultados reales.

## Pruebas

- Unitarias para curvas, histéresis, mezcla de sensores y reglas de seguridad.
- De fallos con el simulador: sensor perdido, ventilador detenido, servicio caído, suspensión y reanudación, y configuración corrupta.
- En mi HP, empieza únicamente con lectura. Antes de cualquier escritura muéstrame qué vas a escribir, de dónde salió ese dato y cómo se revierte, y espera mi aprobación.

## Fases

1. Investigación, licencias y plan.
2. Core, simulador y pruebas.
3. Interfaz funcionando con el simulador.
4. Servicio de Windows y lectura de sensores reales.
5. Control en PC de escritorio y todas las protecciones.
6. Modo laptop y catálogo.
7. Instalador, desinstalador, actualizaciones, README y primera versión beta.
8. Funciones avanzadas.

Empieza solo por la fase 1. Entrégame: hallazgos con enlaces, tabla de dependencias y licencias, arquitectura, riesgos, qué se puede hacer de verdad en mi laptop HP, y las decisiones que necesitas que yo tome.
