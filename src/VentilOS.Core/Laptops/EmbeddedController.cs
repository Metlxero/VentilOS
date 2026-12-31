namespace VentilOS.Core.Laptops;

/// <summary>Puertos 0x62 y 0x66, los únicos que hacen falta para hablar con el chip de una laptop.</summary>
public interface IEcPorts
{
    byte ReadPort(byte port);
    void WritePort(byte port, byte value);
}

/// <summary>Registros del chip. Un error de comunicación llega como <see cref="IOException"/>.</summary>
public interface IEcRegisters
{
    byte Read(byte register);
    void Write(byte register, byte value);
}

/// <summary>Protocolo de lectura y escritura que define ACPI para el controlador integrado (capítulo 12).</summary>
public sealed class EmbeddedController(IEcPorts ports) : IEcRegisters
{
    private const byte Data = 0x62, Command = 0x66;
    private const byte ReadCommand = 0x80, WriteCommand = 0x81;
    private const byte OutputFull = 0x01, InputFull = 0x02;
    private const int Spins = 500, Attempts = 5;

    public byte Read(byte register)
    {
        for (var i = 0; i < Attempts; i++)
        {
            if (!Send(Command, ReadCommand) || !Send(Data, register) || !WaitFor(InputFull, false) || !WaitFor(OutputFull, true)) continue;
            return ports.ReadPort(Data);
        }

        throw new IOException($"El chip no respondió al leer el registro {register}.");
    }

    public void Write(byte register, byte value)
    {
        for (var i = 0; i < Attempts; i++)
            if (Send(Command, WriteCommand) && Send(Data, register) && Send(Data, value) && WaitFor(InputFull, false))
                return;
        throw new IOException($"El chip no respondió al escribir el registro {register}.");
    }

    private bool Send(byte port, byte value)
    {
        if (!WaitFor(InputFull, false)) return false;
        ports.WritePort(port, value);
        return true;
    }

    private bool WaitFor(byte flag, bool set)
    {
        for (var i = 0; i < Spins; i++)
            if ((ports.ReadPort(Command) & flag) != 0 == set)
                return true;
        return false;
    }
}
