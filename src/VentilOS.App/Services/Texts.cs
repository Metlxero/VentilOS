using System.Globalization;
using Avalonia.Markup.Xaml;

namespace VentilOS.App.Services;

/// <summary>Textos de la interfaz en español e inglés. Al cambiar el idioma se vuelve a crear la vista.</summary>
public static class Texts
{
    public static bool IsEnglish { get; private set; }

    /// <summary>Formato de números del país del usuario, si coincide con el idioma elegido.</summary>
    public static CultureInfo Culture =>
        CultureInfo.CurrentCulture.TwoLetterISOLanguageName == (IsEnglish ? "en" : "es")
            ? CultureInfo.CurrentCulture
            : CultureInfo.GetCultureInfo(IsEnglish ? "en-US" : "es-MX");

    /// <summary>Español, salvo que la persona elija inglés en Ajustes.</summary>
    public static void Use(string? language) => IsEnglish = language == "en";

    public static IReadOnlyCollection<string> Keys => All.Keys;

    public static (string Spanish, string English) Both(string key) => All[key];

    public static string Get(string key) => IsEnglish ? All[key].En : All[key].Es;

    public static string Format(string key, params object[] values) => string.Format(Culture, Get(key), values);

    /// <summary>Traduce los nombres genéricos de sensores y ventiladores. Los propios del hardware se respetan.</summary>
    public static string Name(string name)
    {
        if (!IsEnglish) return name;
        if (Names.TryGetValue(name, out var english)) return english;
        foreach (var (start, translated) in Prefixes)
            if (name.StartsWith(start, StringComparison.Ordinal)) return translated + name[start.Length..];
        return name;
    }

    private static readonly (string Start, string English)[] Prefixes =
    [
        ("Procesador, núcleo ", "Processor, core "), ("Memoria RAM, módulo ", "Memory (RAM), module "),
        ("Disco ", "Disk "), ("Ventilador ", "Fan "),
    ];

    public static bool Has(string key) => All.ContainsKey(key);

    private static readonly Dictionary<string, (string Es, string En)> All = new()
    {
        ["nav.home"] = ("Inicio", "Home"),
        ["nav.details"] = ("Detalles", "Details"),
        ["nav.settings"] = ("Ajustes", "Settings"),

        ["welcome.title"] = ("Elige cuánto ruido hace tu computadora", "Choose how loud your computer is"),
        ["welcome.title.read"] = ("Mira cómo está tu computadora", "See how your computer is doing"),
        ["welcome.can"] = (
            "Aquí puedes hacer que los ventiladores giren más despacio para tener silencio, o más rápido para enfriar. Si algo se calienta demasiado, suben solos.",
            "Slow the fans down for silence, or speed them up to cool things off. If something gets too hot, they speed up on their own."),
        ["welcome.cannot"] = (
            "En esta computadora no se puede cambiar la velocidad del ventilador, pero sí puedes ver sus temperaturas.",
            "The fan speed can't be changed on this computer, but you can see its temperatures."),
        ["welcome.promise"] = (
            "Puedes volver al modo automático cuando quieras.",
            "You can go back to automatic at any time."),
        ["welcome.allow"] = ("Permitir y empezar", "Allow and start"),
        ["welcome.look"] = ("Solo ver las temperaturas", "Just show temperatures"),
        ["welcome.start"] = ("Ver las temperaturas", "Show temperatures"),
        ["welcome.machine"] = ("Esta computadora: {0}", "This computer: {0}"),
        ["machine.unknown"] = ("modelo no reconocido", "model not recognized"),

        ["home.cool"] = ("Tu computadora está fresca", "Your computer is cool"),
        ["home.warm"] = ("Tu computadora está algo caliente", "Your computer is a bit warm"),
        ["home.hot"] = ("Tu computadora está muy caliente", "Your computer is very hot"),
        ["home.unknown"] = ("No se puede leer la temperatura", "The temperature can't be read"),
        ["home.connecting"] = ("Leyendo tu computadora", "Reading your computer"),
        ["home.off"] = ("La lectura está apagada", "Reading is off"),
        ["home.activate.title"] = ("Activa la lectura de sensores", "Turn on sensor reading"),
        ["home.update.title"] = ("Hay que actualizar la lectura de sensores", "Sensor reading needs an update"),
        ["home.activate.body"] = (
            "Windows te pedirá permiso para instalar un servicio que lee tu computadora. No cambia ningún ventilador hasta que tú lo permitas.",
            "Windows will ask for permission to install a service that reads your computer. It changes no fan until you allow it."),
        ["home.activate.button"] = ("Activar", "Turn on"),
        ["home.activate.declined"] = ("Windows no recibió tu permiso, así que no se cambió nada.", "Windows didn't get your permission, so nothing changed."),
        ["home.activate.failed"] = (
            "No se pudo activar. Reinicia la computadora y prueba otra vez. Si sigue igual, vuelve a instalar VentilOS.",
            "It couldn't be turned on. Restart the computer and try again. If that doesn't help, reinstall VentilOS."),
        ["home.driver.title"] = ("Falta una pieza para ver la temperatura del procesador", "One piece is missing to see the processor temperature"),
        ["home.driver.body"] = (
            "Se llama PawnIO, es gratis y de código abierto. Descárgala de su página oficial e instálala.",
            "It's called PawnIO, and it's free and open source. Download it from its official page and install it."),
        ["home.driver.button"] = ("Abrir la página oficial", "Open the official page"),
        ["fan.turning"] = ("El ventilador está girando", "The fan is spinning"),
        ["fan.none"] = ("Tu computadora no informa la velocidad de su ventilador", "Your computer doesn't report its fan speed"),
        ["fan.nodata"] = ("No se sabe a qué velocidad gira el ventilador", "The fan speed is unknown"),
        ["fan.stopped"] = ("El ventilador está detenido", "The fan is stopped"),
        ["fan.slow"] = ("El ventilador gira despacio", "The fan is spinning slowly"),
        ["fan.medium"] = ("El ventilador gira a velocidad media", "The fan is spinning at medium speed"),
        ["fan.fast"] = ("El ventilador gira rápido", "The fan is spinning fast"),
        ["fan.full"] = ("El ventilador gira al máximo", "The fan is spinning at full speed"),
        ["home.rpm"] = ("vueltas por minuto (RPM)", "turns per minute (RPM)"),
        ["home.percent"] = ("de su velocidad máxima", "of its top speed"),
        ["home.speed"] = ("Velocidad", "Speed"),
        ["home.temperatures"] = ("Temperaturas", "Temperatures"),
        ["home.otherfans"] = ("Otros ventiladores", "Other fans"),
        ["home.more"] = ("y {0} más en Detalles", "and {0} more in Details"),
        ["home.custom"] = ("Estás usando tu propio ajuste. Elige una tecla para cambiarlo.", "You're using your own setting. Pick a key to change it."),
        ["home.readonly.title"] = ("En esta computadora no se puede cambiar la velocidad", "The speed can't be changed on this computer"),
        ["home.nothing.title"] = ("Esta computadora no comparte sus datos", "This computer doesn't share its data"),
        ["home.permission.title"] = ("Los ventiladores están en automático", "The fans are on automatic"),
        ["home.permission.body"] = ("Da permiso para elegir tú la velocidad.", "Give permission to choose the speed yourself."),
        ["home.permission.button"] = ("Permitir", "Allow"),
        ["home.tip"] = (
            "Para que haga menos ruido, cierra los programas que no uses, deja libres las rejillas de aire y elige el modo de energía más eficiente de Windows.",
            "To make it quieter, close programs you don't use, keep the air vents clear and choose the most efficient power mode in Windows."),
        ["home.power.button"] = ("Abrir la energía de Windows", "Open Windows power settings"),

        ["key.automatic"] = ("Automático", "Automatic"),
        ["key.silent"] = ("Silencio", "Quiet"),
        ["key.balanced"] = ("Normal", "Normal"),
        ["key.gaming"] = ("Fuerte", "Strong"),
        ["key.maximum"] = ("Máximo", "Maximum"),
        ["key.automatic.about"] = ("Tu computadora decide la velocidad, como venía de fábrica.", "Your computer decides the speed, as it did out of the box."),
        ["key.silent.about"] = ("Gira lo más despacio posible. Sube solo si hace falta.", "Spins as slowly as possible. Speeds up only when needed."),
        ["key.balanced.about"] = ("Un punto medio entre silencio y frescura.", "A middle ground between quiet and cool."),
        ["key.gaming.about"] = ("Enfría más. Va bien para jugar o editar video.", "Cools more. Good for gaming or video editing."),
        ["key.maximum.about"] = ("Enfría todo lo posible. Es lo más ruidoso.", "Cools as much as possible. This is the loudest."),

        ["key.silent.about.modes"] = ("Menos ruido. A cambio, la computadora puede ir algo más lenta.", "Less noise. In return, the computer may run a bit slower."),
        ["key.gaming.about.modes"] = ("Más fuerza para trabajos pesados. También hace más ruido.", "More power for heavy work. It's also louder."),
        ["home.modes"] = (
            "Esta laptop trae tres modos de fábrica, los mismos de Fn + Q. No permite fijar una velocidad exacta.",
            "This laptop has three factory modes, the same ones as Fn + Q. It doesn't allow setting an exact speed."),
        ["home.modes.untested"] = (
            "Tu laptop dice tener estos modos, pero nadie los ha probado en tu modelo. Elige uno: si todo va bien, pulsa Conservar. Si no, se deshace solo en 15 segundos.",
            "Your laptop says it has these modes, but nobody has tried them on your model. Pick one: if all goes well, press Keep. If not, it's undone in 15 seconds."),
        ["fan.mode.automatic"] = ("El ventilador está en automático", "The fan is on automatic"),
        ["fan.mode.quiet"] = ("El ventilador está en silencio", "The fan is on quiet"),
        ["fan.mode.performance"] = ("El ventilador está en fuerte", "The fan is on strong"),

        ["level.cool"] = ("Fresco", "Cool"),
        ["level.warm"] = ("Algo caliente", "Warm"),
        ["level.hot"] = ("Muy caliente", "Very hot"),
        ["level.none"] = ("Sin dato", "No reading"),

        ["component.cpu"] = ("Procesador", "Processor"),
        ["component.gpu"] = ("Tarjeta gráfica", "Graphics card"),
        ["component.memory"] = ("Memoria RAM", "Memory (RAM)"),
        ["component.storage"] = ("Disco", "Disk"),
        ["component.memory.missing"] = ("Este equipo no la informa", "Not reported by this computer"),

        ["alert.critical.title"] = ("Demasiado calor", "Too hot"),
        ["alert.critical.body"] = (
            "Los ventiladores van al máximo hasta que baje la temperatura. Cierra los programas pesados y revisa que las rejillas de aire estén libres.",
            "The fans will run at full speed until it cools down. Close heavy programs and check that the air vents are clear."),
        ["alert.hot.title"] = ("Demasiado calor", "Too hot"),
        ["alert.hot.body"] = (
            "Cierra los programas pesados y revisa que las rejillas de aire estén libres.",
            "Close heavy programs and check that the air vents are clear."),
        ["alert.hot.modes.title"] = ("Demasiado calor", "Too hot"),
        ["alert.hot.modes.body"] = (
            "Silencio queda en pausa hasta que baje la temperatura. Cierra los programas pesados y revisa que las rejillas de aire estén libres.",
            "Quiet is paused until it cools down. Close heavy programs and check that the air vents are clear."),
        ["alert.stalled.title"] = ("Un ventilador no gira", "A fan isn't spinning"),
        ["alert.stalled.body"] = (
            "{0} está detenido. Apaga la computadora y revisa que nada lo trabe.",
            "{0} has stopped. Turn the computer off and check that nothing is blocking it."),
        ["alert.safe.title"] = ("Volvimos al modo automático por seguridad", "Back to automatic for safety"),
        ["alert.safe.body"] = (
            "No se puede leer bien la temperatura. Tu ajuste volverá solo cuando la lectura sea confiable.",
            "The temperature can't be read reliably. Your setting will come back on its own once it can."),
        ["alert.fault.title"] = ("Un ventilador no responde", "A fan isn't responding"),
        ["alert.fault.body"] = (
            "{0} no acepta cambios y quedó en automático. Elige una velocidad para volver a intentarlo.",
            "{0} isn't accepting changes and is back on automatic. Pick a speed to try again."),

        ["trial.title"] = ("Probando: {0}", "Trying out: {0}"),
        ["trial.body"] = ("Se deshace en {0} s si no lo conservas", "Undone in {0} s unless you keep it"),
        ["trial.keep"] = ("Conservar", "Keep"),
        ["trial.undo"] = ("Deshacer", "Undo"),

        ["details.fans"] = ("Ventiladores", "Fans"),
        ["details.sensors"] = ("Sensores", "Sensors"),
        ["details.profile"] = ("Perfil", "Profile"),
        ["details.saveas"] = ("Guardar como perfil", "Save as profile"),
        ["details.profilename"] = ("Nombre del perfil", "Profile name"),
        ["details.save"] = ("Guardar", "Save"),
        ["details.delete"] = ("Borrar perfil", "Delete profile"),
        ["details.custom"] = ("Ajuste propio", "Your setting"),
        ["details.name"] = ("Nombre", "Name"),
        ["details.allow"] = ("Permitir cambiar su velocidad", "Allow changing its speed"),
        ["details.nofans"] = ("Este equipo no informa ventiladores.", "This computer doesn't report any fans."),
        ["details.nosensors"] = ("Este equipo no informa sensores.", "This computer doesn't report any sensors."),
        ["details.mode"] = ("Cómo se controla", "How it's controlled"),
        ["mode.automatic"] = ("Automático", "Automatic"),
        ["mode.fixed"] = ("Velocidad fija", "Fixed speed"),
        ["mode.curve"] = ("Según la temperatura", "By temperature"),
        ["mode.automatic.about"] = ("La computadora decide la velocidad de este ventilador.", "The computer decides this fan's speed."),
        ["details.speed"] = ("Velocidad", "Speed"),
        ["details.floor"] = ("Mínimo seguro: {0} %", "Safe minimum: {0}%"),
        ["details.curve.help"] = (
            "Arrastra los puntos. Doble clic agrega uno y Supr borra el elegido. Con el teclado: Tab cambia de punto y las flechas lo mueven.",
            "Drag the points. Double-click adds one and Delete removes the selected one. With the keyboard, Tab changes point and the arrows move it."),
        ["details.curve.name"] = ("Curva de velocidad según la temperatura", "Speed by temperature curve"),
        ["details.curve.point"] = ("{0} °C, {1} %", "{0} °C, {1}%"),
        ["details.source"] = ("Temperatura que sigue", "Temperature it follows"),
        ["details.mix"] = ("Si eliges varias", "If you pick several"),
        ["mix.maximum"] = ("Usar la más alta", "Use the highest"),
        ["mix.average"] = ("Usar el promedio", "Use the average"),
        ["mix.weighted"] = ("Promedio con pesos", "Weighted average"),
        ["details.weight"] = ("Peso", "Weight"),
        ["details.hysteresis"] = ("Margen antes de bajar (°C)", "Margin before slowing (°C)"),
        ["details.rampup"] = ("Subida (% por segundo)", "Speed up (% per second)"),
        ["details.rampdown"] = ("Bajada (% por segundo)", "Slow down (% per second)"),
        ["details.try"] = ("Probar", "Try it"),
        ["details.pick"] = ("Elige al menos una temperatura", "Pick at least one temperature"),
        ["details.readonly"] = ("Solo lectura en este equipo", "Read-only on this computer"),
        ["details.norestore"] = (
            "No se puede controlar: no se conoce una forma segura de devolverlo al modo automático.",
            "Can't be controlled: there's no known safe way to return it to automatic."),
        ["details.pump"] = ("Bomba de refrigeración líquida. Nunca se detiene.", "Liquid cooling pump. It never stops."),
        ["column.sensor"] = ("Sensor", "Sensor"),
        ["column.now"] = ("Ahora", "Now"),
        ["column.min"] = ("Mínimo", "Lowest"),
        ["column.max"] = ("Máximo", "Highest"),
        ["health.missing"] = ("No responde", "Not responding"),
        ["health.stale"] = ("Dejó de actualizarse", "Stopped updating"),
        ["health.impossible"] = ("Valor imposible", "Impossible value"),
        ["health.frozen"] = ("Parece congelado", "Seems frozen"),

        ["update.available"] = ("Hay una versión nueva, la {0}.", "A new version is available: {0}."),
        ["update.install"] = ("Actualizar", "Update"),
        ["update.later"] = ("Más tarde", "Later"),
        ["update.notes"] = ("Qué cambia", "What's new"),
        ["update.downloading"] = ("Descargando. El programa se cerrará y volverá a abrirse.", "Downloading. The app will close and open again."),
        ["update.failed"] = ("No se pudo descargar o comprobar. No se instaló nada.", "It couldn't be downloaded or verified. Nothing was installed."),
        ["settings.updates"] = ("Actualizaciones", "Updates"),
        ["settings.updates.check"] = ("Avisarme cuando haya una versión nueva", "Tell me when there's a new version"),
        ["settings.updates.about"] = ("Se consulta en GitHub una vez al día. No se envía ningún dato de tu computadora.", "GitHub is checked once a day. No data from your computer is sent."),
        ["settings.version"] = ("Versión {0}", "Version {0}"),
        ["nav.history"] = ("Historial", "History"),
        ["history.10m"] = ("Últimos 10 minutos", "Last 10 minutes"),
        ["history.1h"] = ("Última hora", "Last hour"),
        ["history.24h"] = ("Últimas 24 horas", "Last 24 hours"),
        ["history.range"] = ("Periodo", "Period"),
        ["history.choose"] = ("Qué mostrar", "What to show"),
        ["history.csv"] = ("Guardar para Excel", "Save for Excel"),
        ["history.saved"] = ("Historial guardado", "History saved"),
        ["history.nodata"] = ("Sin datos en este periodo", "No data for this period"),
        ["history.summary"] = ("Mín. {0}, prom. {1}, máx. {2} {3}", "Min {0}, avg {1}, max {2} {3}"),
        ["history.about"] = ("Se anota mientras el programa está abierto o junto al reloj. Se borra al cerrarlo.", "Recorded while the app is open or by the clock. It's cleared when you close it."),
        ["test.thermal.title"] = ("Prueba de calor", "Heat test"),
        ["test.thermal.body"] = ("Pone a trabajar el procesador tres minutos y mide cuánto se calienta. Hazla antes y después de limpiar la computadora, con la misma velocidad de ventilador, para ver si mejoró. Se detiene sola si se calienta demasiado.", "Makes the processor work for three minutes and measures how hot it gets. Run it before and after cleaning the computer, with the same fan speed, to see if it improved. It stops on its own if it gets too hot."),
        ["test.thermal.start"] = ("Empezar la prueba", "Start the test"),
        ["test.thermal.resting"] = ("Midiendo en reposo. No abras otros programas.", "Measuring at rest. Don't open other programs."),
        ["test.thermal.working"] = ("Trabajando al máximo. Es normal que el ventilador suene más.", "Working at full power. It's normal for the fan to get louder."),
        ["test.thermal.toohot"] = ("Se detuvo porque el procesador llegó casi a su límite. Revisa que las rejillas de aire estén libres.", "It stopped because the processor almost reached its limit. Check that the air vents are clear."),
        ["test.thermal.noreadings"] = ("Se detuvo porque no llegaban las temperaturas del procesador.", "It stopped because processor temperatures weren't arriving."),
        ["test.thermal.result"] = ("Con trabajo intenso llegó a {0} °C. En reposo estaba a {1} °C.", "Under heavy work it reached {0} °C. At rest it was at {1} °C."),
        ["test.thermal.compare"] = ("Esta vez llegó a {0} °C. En la prueba del {2} llegó a {1} °C.", "This time it reached {0} °C. In the test on {2} it reached {1} °C."),
        ["test.thermal.now"] = ("Ahora", "Now"),
        ["test.thermal.before"] = ("Antes", "Before"),
        ["hint.about"] = ("Son indicios, no un diagnóstico seguro. También influyen el clima y los programas abiertos.", "These are clues, not a certain diagnosis. Room temperature and open programs matter too."),
        ["hint.hotatrest"] = ("Está caliente sin hacer nada. Puede haber polvo, una rejilla tapada o un programa trabajando de fondo.", "It's hot while idle. There may be dust, a blocked vent or a program working in the background."),
        ["hint.quickrise"] = ("La temperatura subió casi de golpe. La pasta térmica podría estar seca o el disipador flojo.", "The temperature jumped almost at once. The thermal paste might be dry or the heatsink loose."),
        ["hint.hotterthanbefore"] = ("Se calienta más que la vez anterior. Puede ser polvo acumulado o un lugar con menos ventilación.", "It gets hotter than last time. It could be dust or a spot with less airflow."),
        ["hint.slowerfan"] = ("El ventilador giró más despacio que la vez anterior. Puede estar sucio, desgastado o con otra velocidad elegida.", "The fan spun slower than last time. It may be dirty, worn or set to another speed."),
        ["hint.coolerthanbefore"] = ("Se calienta menos que la vez anterior. El cambio parece haber ayudado.", "It gets less hot than last time. The change seems to have helped."),
        ["hint.nothingunusual"] = ("No se ve nada fuera de lo común.", "Nothing looks out of the ordinary."),
        ["notice.hot.title"] = ("Tu computadora está muy caliente", "Your computer is very hot"),
        ["notice.hot.body"] = ("El procesador lleva un rato a {0}. Cierra programas que no uses y deja libres las rejillas de aire.", "The processor has been at {0} for a while. Close programs you don't use and keep the air vents clear."),
        ["settings.notices"] = ("Avisos y atajos", "Alerts and shortcuts"),
        ["settings.alert"] = ("Avisarme si el procesador se mantiene a", "Tell me if the processor stays at"),
        ["settings.overlay"] = ("Mostrar la temperatura encima de los demás programas", "Show the temperature on top of other programs"),
        ["settings.hotkeys"] = ("Usar atajos de teclado", "Use keyboard shortcuts"),
        ["settings.hotkeys.about"] = ("Ctrl + Alt + F6 Automático, F7 Silencio, F8 Normal, F9 Fuerte, F10 Máximo", "Ctrl + Alt + F6 Automatic, F7 Silent, F8 Normal, F9 Strong, F10 Maximum"),
        ["settings.share"] = ("Compartir en GitHub", "Share on GitHub"),
        ["settings.share.copied"] = ("El informe está copiado. Pégalo en la página que se abrió, revísalo y decide si lo envías.", "The report is copied. Paste it on the page that opened, review it and decide whether to send it."),
        ["rule.title"] = ("Cambiar la velocidad sola", "Change speed automatically"),
        ["rule.about"] = ("Funciona mientras el programa está abierto o junto al reloj. Al terminar, vuelve la velocidad que tenías.", "Works while the app is open or by the clock. Afterwards, your previous speed comes back."),
        ["rule.when"] = ("Cuándo", "When"),
        ["rule.use"] = ("Velocidad", "Speed"),
        ["rule.program"] = ("Al abrir un programa", "When a program opens"),
        ["rule.hours"] = ("A ciertas horas", "At certain hours"),
        ["rule.battery"] = ("Al usar la batería", "When on battery"),
        ["rule.program.name"] = ("Nombre del programa", "Program name"),
        ["rule.from"] = ("De", "From"),
        ["rule.to"] = ("a", "to"),
        ["rule.add"] = ("Agregar", "Add"),
        ["rule.remove"] = ("Quitar", "Remove"),
        ["rule.noprogram"] = ("Escribe o elige un programa.", "Type or choose a program."),
        ["rule.samehour"] = ("Elige dos horas distintas.", "Choose two different hours."),
        ["rule.toomany"] = ("Ya hay demasiadas. Quita alguna primero.", "There are too many. Remove one first."),
        ["rule.program.is"] = ("Con {0} abierto: {1}", "With {0} open: {1}"),
        ["rule.hours.is"] = ("De {0} a {1}: {2}", "From {0} to {1}: {2}"),
        ["rule.battery.is"] = ("Con la batería: {0}", "On battery: {0}"),
        ["plugins.title"] = ("Complementos", "Plugins"),
        ["plugins.about"] = ("Son programas de otras personas y corren en tu computadora. Permite solo los que conozcas.", "These are programs made by other people that run on your computer. Only allow ones you know."),
        ["settings.look"] = ("Apariencia", "Appearance"),
        ["settings.theme"] = ("Colores", "Colors"),
        ["theme.system"] = ("Igual que el sistema", "Same as system"),
        ["theme.light"] = ("Claros", "Light"),
        ["theme.dark"] = ("Oscuros", "Dark"),
        ["settings.language"] = ("Idioma", "Language"),
        ["settings.motion"] = ("Mantener quieto el dibujo del ventilador", "Keep the fan drawing still"),
        ["settings.tray"] = ("Al cerrar la ventana, seguir junto al reloj", "When the window closes, stay by the clock"),
        ["settings.start"] = ("Abrir junto al reloj al encender la computadora", "Open by the clock when the computer starts"),
        ["settings.startfailed"] = ("Windows no permitió cambiar el inicio automático.", "Windows didn't allow changing automatic start."),
        ["settings.report"] = ("Guardar un informe", "Save a report"),
        ["settings.report.about"] = (
            "Un archivo de texto con el modelo, los sensores y los ventiladores. No incluye números de serie.",
            "A text file with the model, sensors and fans. It has no serial numbers."),
        ["settings.reportsaved"] = ("Informe guardado", "Report saved"),
        ["settings.reader"] = ("Lectura de sensores", "Sensor reading"),
        ["settings.reader.about"] = (
            "Es un servicio de Windows que lee tu computadora y mueve los ventiladores que permitas. Al quitarlo, vuelven a automático.",
            "It's a Windows service that reads your computer and drives the fans you allow. When removed, they go back to automatic."),
        ["settings.reader.remove"] = ("Quitar la lectura", "Remove reading"),
        ["settings.reader.removed"] = ("Se quitó la lectura de sensores", "Sensor reading was removed"),
        ["settings.reader.failed"] = ("No se pudo quitar. Reinicia la computadora y prueba otra vez.", "It couldn't be removed. Restart the computer and try again."),
        ["settings.safety"] = ("Protección", "Protection"),
        ["settings.critical"] = ("Ventiladores al máximo si se llega a", "Fans at full speed when reaching"),
        ["settings.critical.about"] = (
            "Se aplica siempre, sin importar la velocidad que elijas. Si no sabes qué poner, deja 90 °C.",
            "Always applies, whatever speed you choose. If you're not sure, leave it at 90 °C."),
        ["settings.permission"] = ("Control de los ventiladores", "Fan control"),
        ["settings.revoke"] = ("Quitar permiso y volver a automático", "Remove permission and go back to automatic"),
        ["settings.grant"] = ("Permitir", "Allow"),
        ["settings.machine"] = ("Esta computadora", "This computer"),
        ["settings.backup"] = ("Copia de tus ajustes", "Backup of your settings"),
        ["settings.export"] = ("Guardar una copia", "Save a copy"),
        ["settings.import"] = ("Usar una copia", "Use a copy"),
        ["settings.exported"] = ("Copia guardada", "Copy saved"),
        ["settings.importfailed"] = ("Ese archivo no es una copia válida. Tus ajustes no cambiaron.", "That file isn't a valid copy. Your settings didn't change."),
        ["settings.filefailed"] = ("No se pudo abrir o guardar el archivo. Prueba en otra carpeta.", "The file couldn't be opened or saved. Try another folder."),
        ["settings.recovered"] = ("Tus ajustes estaban dañados y se recuperó la última copia.", "Your settings were damaged, so the last copy was restored."),
        ["settings.reset"] = ("Tus ajustes estaban dañados y se empezó de cero.", "Your settings were damaged, so everything was reset."),
        ["settings.savefailed"] = ("No se pudieron guardar tus ajustes. Se perderán al cerrar.", "Your settings couldn't be saved. They'll be lost when you close."),

        ["support.desktop"] = ("Se puede cambiar la velocidad de sus ventiladores.", "Its fan speed can be changed."),
        ["support.laptop"] = ("Modelo reconocido. Se puede cambiar la velocidad del ventilador.", "Recognized model. Its fan speed can be changed."),
        ["support.modes.untested"] = (
            "Tu laptop dice tener modos de ventilador. Puedes probarlos, aunque nadie lo ha hecho aún en este modelo.",
            "Your laptop says it has fan modes. You can try them, although nobody has on this model yet."),
        ["support.notincatalog"] = ("Este modelo todavía no está en la lista de laptops compatibles.", "This model isn't on the list of supported laptops yet."),
        ["support.unknown"] = ("La computadora no informa su modelo, así que no se puede comprobar si es compatible.", "The computer doesn't report its model, so support can't be checked."),
        ["support.unsafe"] = ("Hay datos de este modelo, pero no son lo bastante seguros para usarlos.", "There is data for this model, but it isn't safe enough to use."),
        ["support.notconfirmed"] = (
            "Hay datos de este modelo, pero el ventilador no responde como se esperaba. Solo se lee, por seguridad.",
            "There is data for this model, but its fan doesn't respond as expected. It's read-only, to be safe."),
        ["support.driver"] = ("Este modelo es compatible. Falta instalar PawnIO para cambiar la velocidad.", "This model is supported. PawnIO is needed to change the speed."),
        ["component.needsdriver"] = ("Falta PawnIO", "PawnIO is missing"),
        ["support.nocontroller"] = ("La placa de esta PC no permite cambiar la velocidad de los ventiladores.", "This PC's board doesn't allow changing the fan speed."),

        ["home.restart.title"] = ("Reinicia tu computadora cuando puedas", "Restart your computer when you can"),
        ["home.restart.body"] = (
            "El programa se cerró de golpe y un ventilador quedó al máximo por seguridad. Al reiniciar vuelve a la normalidad.",
            "The program closed unexpectedly and a fan was left at full speed to be safe. Restarting brings it back to normal."),
        ["home.conflict.title"] = ("Otro programa también controla los ventiladores", "Another program also controls the fans"),
        ["home.conflict.body"] = ("Cierra {0} para que no se contradigan.", "Close {0} so they don't work against each other."),
        ["test.title"] = ("Comprobemos: {0}", "Let's check: {0}"),
        ["test.body"] = (
            "Girará al máximo durante 8 segundos y luego vuelve a automático. Acerca el oído: así sabemos que responde.",
            "It will spin at full speed for 8 seconds, then go back to automatic. Listen closely: that's how we know it responds."),
        ["test.start"] = ("Hacer la prueba", "Run the test"),
        ["test.running"] = ("Girando al máximo", "Spinning at full speed"),
        ["test.ask"] = ("¿Lo escuchaste girar más fuerte?", "Did you hear it spin faster?"),
        ["test.ask.rpm"] = ("Pasó de {0} a {1} vueltas por minuto. ¿Lo escuchaste girar más fuerte?", "It went from {0} to {1} turns per minute. Did you hear it spin faster?"),
        ["test.yes"] = ("Sí, funciona", "Yes, it works"),
        ["test.no"] = ("No, dejarlo en automático", "No, leave it on automatic"),
        ["test.again"] = ("Repetir", "Repeat"),
        ["test.aborted"] = (
            "La prueba se detuvo porque la computadora está caliente o falta una lectura. Espera un poco y repítela.",
            "The test stopped because the computer is hot or a reading is missing. Wait a moment and try again."),
        ["review.title"] = ("Antes de cambiar el ventilador", "Before changing the fan"),
        ["review.body"] = (
            "Otras personas compartieron datos para tu modelo exacto. Con ellos, el programa le dice al ventilador a qué velocidad girar.",
            "Other people have shared data for your exact model. The program uses it to tell the fan how fast to spin."),
        ["review.undo"] = (
            "No se toca el BIOS y nada queda guardado en el equipo. Puedes volver a automático cuando quieras. Apagar la computadora por completo también suele hacerlo.",
            "The BIOS isn't touched and nothing is stored in the computer. You can go back to automatic any time. Fully turning the computer off usually does it too."),
        ["review.risk"] = (
            "Nadie lo ha probado aún con este programa en tu modelo. Si Windows se congela por completo, el ventilador puede quedarse en su última velocidad hasta apagar.",
            "Nobody has tried it with this program on your model yet. If Windows freezes completely, the fan may stay at its last speed until you turn it off."),
        ["review.risk.tested"] = (
            "Alguien ya lo probó en este mismo modelo. Si Windows se congela por completo, el ventilador puede quedarse en su última velocidad hasta apagar.",
            "Someone has already tried it on this same model. If Windows freezes completely, the fan may stay at its last speed until you turn it off."),
        ["review.body.modes"] = (
            "El programa le pide a tu laptop uno de los tres modos que trae de fábrica, los mismos que cambias con Fn + Q.",
            "The program asks your laptop for one of its three factory modes, the same ones you switch with Fn + Q."),
        ["review.undo.modes"] = (
            "No se toca el BIOS. Puedes volver a Automático cuando quieras, y el programa también lo hace al cerrarse.",
            "The BIOS isn't touched. You can go back to Automatic any time, and the program also does so when it stops."),
        ["review.risk.modes"] = (
            "Ya se probó en este mismo modelo. En los tres modos, la velocidad y la temperatura las sigue cuidando tu laptop.",
            "It has been tried on this same model. In all three modes, your laptop still looks after the speed and the temperature."),
        ["review.risk.modes.untested"] = (
            "Nadie lo ha probado aún en tu modelo. Tu laptop dice que tiene estos modos, y cada cambio se deshace en 15 segundos si no lo conservas.",
            "Nobody has tried it on your model yet. Your laptop says it has these modes, and each change is undone in 15 seconds unless you keep it."),
        ["review.accept"] = ("Aceptar y probar", "Accept and test"),
        ["review.back"] = ("Volver", "Go back"),
        ["review.details"] = ("Qué se escribe exactamente", "What exactly is written"),
        ["review.source"] = ("Datos de {0}. Autor: {1}.", "Data from {0}. Author: {1}."),
        ["review.restore"] = ("Para volver a automático:", "To go back to automatic:"),
        ["refusal.close"] = ("Entendido", "Got it"),
        ["refusal.hot"] = ("La computadora está caliente para hacer la prueba. Espera a que baje de 75 °C.", "The computer is too hot for the test. Wait until it's below 75 °C."),
        ["refusal.test"] = ("Primero hay que comprobar ese ventilador en Inicio.", "That fan needs to be checked on Home first."),
        ["refusal.sensor"] = ("Ese ajuste usa un sensor que ya no está. Tus ventiladores siguen como estaban.", "That setting uses a sensor that's gone. Your fans stay as they were."),
        ["refusal.other"] = ("No se pudo hacer ese cambio. Tus ventiladores siguen como estaban.", "That change couldn't be made. Your fans stay as they were."),
        ["details.modes"] = ("Esta laptop se controla por modos. Elígelos en Inicio.", "This laptop is controlled by modes. Pick them on Home."),
        ["details.needstest"] = ("Falta comprobar que responde. Haz la prueba en Inicio.", "It still needs a check. Run the test on Home."),
        ["details.ispump"] = ("Es una bomba de refrigeración líquida", "It's a liquid cooling pump"),
        ["details.identify"] = ("Identificar", "Identify"),
        ["details.identify.about"] = ("Lo sube al máximo 8 segundos para saber cuál es", "Runs it at full speed for 8 seconds so you can tell which one it is"),
        ["details.measure"] = ("Medir su mínimo", "Measure its minimum"),
        ["details.measure.about"] = ("Lo detiene un momento para saber a qué velocidad arranca. Tarda unos 2 minutos.", "Stops it briefly to find the speed it starts at. Takes about 2 minutes."),
        ["details.running"] = ("Prueba en curso", "Test in progress"),
        ["details.stop"] = ("Detener", "Stop"),
        ["details.measured"] = ("Arranca al {0} % y llega a {1} RPM.", "Starts at {0}% and reaches {1} RPM."),
        ["details.limit"] = ("Sin pasar de", "Without going over"),
        ["mode.quiet"] = ("Lo más silencioso", "As quiet as possible"),
        ["mode.quiet.about"] = ("Busca poco a poco la velocidad más baja que mantiene esa temperatura.", "Slowly finds the lowest speed that keeps that temperature."),

        ["tray.open"] = ("Abrir", "Open"),
        ["tray.quit"] = ("Salir", "Quit"),

        ["sim.title"] = ("Simulador", "Simulator"),
        ["sim.about"] = ("Datos de prueba", "Test data"),
        ["sim.load"] = ("Uso", "Load"),
        ["sim.fault"] = ("Falla", "Fault"),
        ["sim.desktop"] = ("PC", "Desktop"),
        ["sim.laptop"] = ("Laptop compatible", "Supported laptop"),
        ["sim.modes"] = ("Laptop con modos", "Laptop with modes"),
        ["sim.modes.untested"] = ("Laptop con modos, sin probar", "Laptop with modes, untested"),
        ["sim.locked"] = ("Laptop no compatible", "Unsupported laptop"),
        ["sim.worst"] = ("Caso extremo", "Worst case"),
        ["sim.empty"] = ("Sin sensores", "No sensors"),
        ["sim.fault.none"] = ("Ninguna", "None"),
        ["sim.fault.hot"] = ("Demasiado calor", "Too hot"),
        ["sim.fault.sensor"] = ("Sensor perdido", "Lost sensor"),
        ["sim.fault.fan"] = ("Ventilador trabado", "Blocked fan"),
        ["sim.fault.write"] = ("Ventilador no responde", "Fan not responding"),

        ["name.fan"] = ("Ventilador", "Fan"),
        ["name.gpu"] = ("Tarjeta gráfica", "Graphics card"),
        ["name.gpu.hot"] = ("Tarjeta gráfica, punto más caliente", "Graphics card, hottest spot"),
        ["name.gpu.memory"] = ("Tarjeta gráfica, memoria", "Graphics card, memory"),
        ["name.gpu.fan"] = ("Ventilador de la tarjeta gráfica", "Graphics card fan"),
        ["name.load"] = ("Uso", "Load"),
        ["name.cpu.package"] = ("Procesador", "Processor"),
        ["name.cpu.core1"] = ("Procesador, núcleo 1", "Processor, core 1"),
        ["name.cpu.core2"] = ("Procesador, núcleo 2", "Processor, core 2"),
        ["name.disk"] = ("Disco", "Disk"),
        ["name.ram"] = ("Memoria RAM", "Memory (RAM)"),
        ["name.cpu.load"] = ("Uso del procesador", "Processor load"),
        ["name.cpu.power"] = ("Consumo del procesador", "Processor power"),
        ["name.cpu.fan"] = ("Ventilador del procesador", "Processor fan"),
        ["name.case.fan"] = ("Ventilador del gabinete", "Case fan"),
        ["name.pump"] = ("Bomba", "Pump"),
    };

    private static readonly Dictionary<string, string> Names = All
        .Where(t => t.Key.StartsWith("name.", StringComparison.Ordinal)).ToDictionary(t => t.Value.Es, t => t.Value.En);
}

/// <summary>Uso en XAML: Text="{s:T home.speed}".</summary>
public sealed class T(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Texts.Get(key);
}
