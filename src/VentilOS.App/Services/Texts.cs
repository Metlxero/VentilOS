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
        ["welcome.version"] = (
            "Aquí ves la temperatura de tu computadora y la velocidad de su ventilador. Esta versión todavía no la cambia.",
            "See your computer's temperature and its fan speed. This version can't change it yet."),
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
            "Windows te pedirá permiso. Solo se leen temperaturas y velocidad: no se cambia nada en tus ventiladores.",
            "Windows will ask for permission. It only reads temperatures and speed: nothing about your fans is changed."),
        ["home.activate.button"] = ("Activar", "Turn on"),
        ["home.activate.declined"] = ("Windows no recibió tu permiso, así que no se cambió nada.", "Windows didn't get your permission, so nothing changed."),
        ["home.activate.failed"] = (
            "No se pudo activar. Descomprime la carpeta completa del programa y prueba otra vez.",
            "It couldn't be turned on. Extract the program's whole folder and try again."),
        ["home.driver.title"] = ("Falta una pieza para ver la temperatura del procesador", "One piece is missing to see the processor temperature"),
        ["home.driver.body"] = (
            "Se llama PawnIO, es gratis y de código abierto. Descárgala de su página oficial e instálala.",
            "It's called PawnIO, and it's free and open source. Download it from its official page and install it."),
        ["home.driver.button"] = ("Abrir la página oficial", "Open the official page"),
        ["home.version.title"] = ("Por ahora solo puedes mirar", "For now you can only look"),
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
            "Para que haga menos ruido, cierra los programas que no uses y deja libres las rejillas de aire.",
            "To make it quieter, close programs you don't use and keep the air vents clear."),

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
        ["details.version"] = ("Esta versión todavía no cambia la velocidad", "This version can't change the speed yet"),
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
            "Es un servicio de Windows que lee tu computadora. Quítalo antes de borrar el programa.",
            "It's a Windows service that reads your computer. Remove it before deleting the program."),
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
        ["support.notincatalog"] = ("Este modelo todavía no está en la lista de laptops compatibles.", "This model isn't on the list of supported laptops yet."),
        ["support.unknown"] = ("La computadora no informa su modelo, así que no se puede comprobar si es compatible.", "The computer doesn't report its model, so support can't be checked."),
        ["support.unsafe"] = ("Hay datos de este modelo, pero no son lo bastante seguros para usarlos.", "There is data for this model, but it isn't safe enough to use."),
        ["support.version"] = ("Esta versión lee las temperaturas, pero todavía no cambia la velocidad.", "This version reads temperatures but can't change the speed yet."),
        ["component.needsdriver"] = ("Falta PawnIO", "PawnIO is missing"),
        ["support.nocontroller"] = ("La placa de esta PC no permite cambiar la velocidad de los ventiladores.", "This PC's board doesn't allow changing the fan speed."),

        ["tray.open"] = ("Abrir", "Open"),
        ["tray.quit"] = ("Salir", "Quit"),

        ["sim.title"] = ("Simulador", "Simulator"),
        ["sim.about"] = ("Datos de prueba", "Test data"),
        ["sim.load"] = ("Uso", "Load"),
        ["sim.fault"] = ("Falla", "Fault"),
        ["sim.desktop"] = ("PC", "Desktop"),
        ["sim.laptop"] = ("Laptop compatible", "Supported laptop"),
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
