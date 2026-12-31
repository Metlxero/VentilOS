using System.Buffers.Binary;
using System.Text;

namespace VentilOS.Core.Laptops;

/// <summary>
/// Tabla DSDT que el fabricante guarda en el BIOS. Solo se busca en qué registro del chip pone cada campo;
/// no se ejecuta nada de lo que contiene.
/// </summary>
public sealed class AcpiTable
{
    private const int HeaderSize = 36;
    private const byte ExtendedPrefix = 0x5B, FieldCode = 0x81;
    private const byte Reserved = 0, Access = 1, Connection = 2, ExtendedAccess = 3;

    private readonly byte[] _data;

    /// <summary>Nombre que el fabricante le da a la tabla. En muchas HP es el código de la placa.</summary>
    public string Id { get; }

    private AcpiTable(byte[] data) => (_data, Id) = (data, Encoding.ASCII.GetString(data, 16, 8).Trim(' ', '\0'));

    /// <returns>Null si no es una DSDT completa.</returns>
    public static AcpiTable? Read(byte[]? data) =>
        data is { Length: > HeaderSize } && data.AsSpan(0, 4).SequenceEqual("DSDT"u8) && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) == data.Length
            ? new AcpiTable(data) : null;

    /// <summary>
    /// Registro de cada campo, si un mismo bloque los declara todos con un byte completo. Null si no aparecen
    /// juntos, o si hay dos bloques que no coinciden.
    /// </summary>
    public IReadOnlyDictionary<string, byte>? Registers(IReadOnlyCollection<string> names)
    {
        Dictionary<string, byte>? found = null;
        for (var i = HeaderSize; i < _data.Length - 1; i++)
        {
            if (_data[i] != ExtendedPrefix || _data[i + 1] != FieldCode || ReadField(i + 2) is not { } fields || !names.All(fields.ContainsKey)) continue;
            var these = names.ToDictionary(n => n, n => fields[n]);
            if (found is not null && names.Any(n => found[n] != these[n])) return null;
            found = these;
        }

        return found;
    }

    private Dictionary<string, byte>? ReadField(int start)
    {
        var at = start;
        if (Length(ref at) is not { } size || start + size > _data.Length) return null;
        var end = start + size;
        while (at < end && _data[at] is (byte)'\\' or (byte)'^') at++;
        // Nombre de la región y un byte de opciones.
        at += 5;
        var fields = new Dictionary<string, byte>();
        long bit = 0;
        while (at < end)
        {
            switch (_data[at])
            {
                case Reserved:
                    at++;
                    if (Length(ref at) is not { } gap) return null;
                    bit += gap;
                    break;
                case Access: at += 3; break;
                case ExtendedAccess: at += 4; break;
                case Connection: return null;
                default:
                    if (at + 4 >= end) return null;
                    var name = Encoding.ASCII.GetString(_data, at, 4);
                    if (!name.All(c => c is '_' or (>= 'A' and <= 'Z') or (>= '0' and <= '9'))) return null;
                    at += 4;
                    if (Length(ref at) is not { } bits) return null;
                    if (bits == 8 && bit % 8 == 0 && bit / 8 <= byte.MaxValue) fields[name] = (byte)(bit / 8);
                    bit += bits;
                    break;
            }
        }

        return at == end ? fields : null;
    }

    /// <summary>Tamaño en el formato PkgLength de ACPI: de uno a cuatro bytes.</summary>
    private int? Length(ref int at)
    {
        if (at >= _data.Length) return null;
        var first = _data[at++];
        var extra = first >> 6;
        if (extra == 0) return first & 0x3F;
        if (at + extra > _data.Length) return null;
        var value = first & 0x0F;
        for (var i = 0; i < extra; i++) value |= _data[at++] << (4 + 8 * i);
        return value;
    }
}
