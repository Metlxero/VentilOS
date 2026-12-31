using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;
using VentilOS.Core.Safety;

namespace VentilOS.Core.Laptops;

/// <summary>Función DYTC del firmware de Lenovo, a la que se llega por el controlador que Lenovo instala en Windows.</summary>
public interface ILenovoPower
{
    /// <exception cref="IOException">El controlador no está o no respondió.</exception>
    uint Ask(uint order);
}

/// <summary>
/// Los tres modos que muchas Lenovo cambian con Fn + Q. No fijan una velocidad: el firmware sigue moviendo el
/// ventilador y cuidando la temperatura. Significado de cada número: controlador ideapad-laptop de Linux, y el
/// propio firmware de la Yoga 7 14ITL5.
/// </summary>
/// <param name="tested">Alguien lo comprobó en este modelo exacto.</param>
public sealed class LenovoModes(ILenovoPower power, bool tested) : IFanDriver
{
    public const string FanId = "lenovo/modos";
    public const string Method = "DYTC";

    // Consultas: no cambian nada.
    private const uint AskVersion = 0, AskMode = 2, AskFunctions = 3;
    // Únicas órdenes que este programa puede enviar.
    private const uint Performance = 0x0012B001, Quiet = 0x0013B001, Automatic = 0x000FB001;

    private const uint Valid = 1, Enabled = 1 << 8;
    private const int ModeFunction = 11, OldestRevision = 4;
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(2);
    private static readonly string[] TestedModels = ["YOGA 7 14ITL5"];

    private DateTimeOffset _polled;

    public bool RestoresFromAnyProcess => true;
    public bool IsTested => tested;

    /// <summary>Último modo que informó la laptop. Null si no se pudo leer o no es uno de los tres.</summary>
    public FanMode? Mode { get; private set; }

    /// <summary>Lo que contestó la laptop, para el informe.</summary>
    public string Facts { get; private set; } = "sin respuesta";

    public static bool IsTestedModel(MachineIdentity machine) =>
        IsLenovoLaptop(machine) && TestedModels.Contains(ModelName.Normalize(machine.Model));

    /// <summary>
    /// Vale la pena preguntarle a la laptop: es Lenovo y su firmware trae la función. El nombre del modelo no
    /// basta para ofrecer nada: después tiene que contestar <see cref="LooksRight"/>.
    /// </summary>
    public static bool MayHave(MachineIdentity machine, AcpiTable? firmware) =>
        IsLenovoLaptop(machine) && firmware?.Defines(Method) == true;

    /// <summary>Solo pregunta: la función está encendida, admite los modos y ahora mismo está en uno de los tres.</summary>
    public bool LooksRight()
    {
        var (version, functions, mode) = (power.Ask(AskVersion), power.Ask(AskFunctions), power.Ask(AskMode));
        Facts = $"versión 0x{version:X8}, funciones 0x{functions:X8}, modo 0x{mode:X8}";
        Mode = Decode(mode);
        return (version & Valid) != 0 && (version & Enabled) != 0 && version >> 28 >= OldestRevision
            && (functions & Valid) != 0 && (functions >> 16 & 1u << ModeFunction) != 0
            && Mode is not null;
    }

    public void Poll(DateTimeOffset now)
    {
        if (now - _polled < PollEvery && now >= _polled) return;
        _polled = now;
        // Si no contesta, el modo anterior ya no vale.
        Mode = null;
        Mode = Decode(power.Ask(AskMode));
    }

    public void SetMode(string fanId, FanMode mode)
    {
        var answer = power.Ask(mode switch
        {
            FanMode.Quiet => Quiet, FanMode.Performance => Performance, FanMode.Automatic => Automatic,
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        });
        if ((answer & Valid) == 0) throw new IOException($"La laptop rechazó el modo: 0x{answer:X8}.");
        // No basta con que diga que sí: se le vuelve a preguntar en qué modo quedó.
        Mode = Decode(power.Ask(AskMode));
        if (Mode != mode) throw new IOException("La laptop no quedó en el modo pedido.");
    }

    public void Set(string fanId, double percent) => throw new IOException("Esta laptop solo admite modos, no porcentajes.");

    public void Restore(string fanId) => SetMode(fanId, FanMode.Automatic);

    /// <summary>Lo que se escribiría, para mostrarlo antes de pedir permiso.</summary>
    public static ControlMethod Describe()
    {
        const string target = "Controlador de energía de Lenovo", back = "orden 0x000FB001";
        return new ControlMethod("Modos de Lenovo", "ideapad-laptop, de Linux", "David Woodhouse y colaboradores",
        [
            new(target, "orden 0x0013B001", "Silencio", back),
            new(target, "orden 0x0012B001", "Fuerte", back),
            new(target, "orden 0x000FB001", "Automático", "Ya es el modo automático"),
        ]);
    }

    private static bool IsLenovoLaptop(MachineIdentity machine) =>
        machine.FormFactor == FormFactor.Laptop && Vendors.Normalize(machine.Manufacturer) == "LENOVO";

    private static FanMode? Decode(uint answer) => (answer & Valid) == 0 || (answer >> 8 & 0xF) != ModeFunction ? null : (answer >> 12 & 0xF) switch
    {
        2 => FanMode.Performance, 3 => FanMode.Quiet, 0xF => FanMode.Automatic, _ => null,
    };
}
