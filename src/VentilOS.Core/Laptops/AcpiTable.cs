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
    private const byte ExtendedPrefix = 0x5B, FieldCode = 0x81, RegionCode = 0x80, StoreCode = 0x70, MethodCode = 0x14;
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
    /// Registro de cada campo, si un mismo bloque los declara todos con ese tamaño. Null si no aparecen
    /// juntos, o si hay dos bloques que no coinciden.
    /// </summary>
    public IReadOnlyDictionary<string, byte>? Registers(IReadOnlyCollection<string> names, int bits = 8)
    {
        Dictionary<string, byte>? found = null;
        foreach (var block in Blocks())
        {
            var fields = new Dictionary<string, byte>();
            foreach (var f in block.Fields)
                if (f.Bits == bits && f.Bit % 8 == 0 && (f.Bit + bits - 1) / 8 <= byte.MaxValue) fields[f.Name] = (byte)(f.Bit / 8);
            if (!names.All(fields.ContainsKey)) continue;
            var these = names.ToDictionary(n => n, n => fields[n]);
            if (found is not null && names.Any(n => found[n] != these[n])) return null;
            found = these;
        }

        return found;
    }

    /// <summary>
    /// Las zonas donde el fabricante guarda datos del ventilador, con todos sus campos, y los valores fijos que
    /// su firmware escribe en ellos. Es texto para revisar un modelo desconocido: el programa no lo usa para controlar.
    /// </summary>
    public IReadOnlyList<string> FanMap()
    {
        var regions = Regions();
        var lines = new List<string>();
        var fans = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var group in Blocks().Where(b => regions.ContainsKey(b.Region)).GroupBy(b => b.Region))
        {
            var fields = group.SelectMany(b => b.Fields).Distinct().OrderBy(f => f.Bit).ToArray();
            var named = fields.Select(f => f.Name).Where(AboutFans).ToArray();
            if (fields.Length == 0 || (named.Length == 0 && !regions[group.Key].StartsWith(Chip, StringComparison.Ordinal))) continue;
            fans.UnionWith(named);
            if (lines.Count == MaximumRegions) continue;
            lines.Add($"Mapa {group.Key}, {regions[group.Key]}: {string.Join(", ", fields.Take(MaximumFields).Select(f => f.ToString()))}"
                + (fields.Length > MaximumFields ? $" y {fields.Length - MaximumFields} más" : ""));
        }

        foreach (var name in fans)
            if (StoredValues(name) is { Count: > 0 } values) lines.Add($"El firmware escribe en {name}: {string.Join(", ", values)}");
        return lines;
    }

    private const int MaximumRegions = 8, MaximumFields = 500;
    private const string Chip = "chip";

    private sealed record Field(string Name, long Bit, int Bits)
    {
        /// <summary>Registro en hexadecimal. Si no es un byte completo, también el bit y cuántos ocupa.</summary>
        public override string ToString() => Bit % 8 == 0 && Bits == 8 ? $"{Name} {Bit / 8:X2}" : $"{Name} {Bit / 8:X2}.{Bit % 8}/{Bits}";
    }

    private static bool AboutFans(string name) =>
        name.Contains("FAN") || name.Contains("RPM") || name.Contains("PWM") || name.Contains("TAC") || name.Contains("DUST")
        || name is "FA1S" or "FA2S" or "FASF" or "FCMO" or "SPMO" or "FRDC" or "FTGC" or "CRZN" or "FSPD" or "FLVL";

    /// <summary>La tabla trae una función con ese nombre.</summary>
    public bool Defines(string method)
    {
        var name = Encoding.ASCII.GetBytes(method);
        for (var i = HeaderSize; i < _data.Length - 1; i++)
        {
            if (_data[i] != MethodCode) continue;
            // Los dos bits altos dicen cuántos bytes más ocupa el tamaño.
            var at = i + 2 + (_data[i + 1] >> 6);
            if (at + name.Length <= _data.Length && _data.AsSpan(at, name.Length).SequenceEqual(name)) return true;
        }

        return false;
    }

    private IEnumerable<(string Region, List<Field> Fields)> Blocks()
    {
        for (var i = HeaderSize; i < _data.Length - 1; i++)
            if (_data[i] == ExtendedPrefix && _data[i + 1] == FieldCode && ReadField(i + 2) is { } block) yield return block;
    }

    /// <summary>Tipo y dirección de cada zona. Si la dirección se calcula al encender, solo el tipo.</summary>
    private Dictionary<string, string> Regions()
    {
        var found = new Dictionary<string, string>();
        for (var i = HeaderSize; i < _data.Length - 1; i++)
        {
            if (_data[i] != ExtendedPrefix || _data[i + 1] != RegionCode) continue;
            var at = i + 2;
            if (Name(ref at) is not { } name || at >= _data.Length) continue;
            var space = _data[at++] switch { 0 => "memoria", 1 => "puerto", 3 => Chip, _ => null };
            if (space is null) continue;
            var place = Constant(ref at) is { } address ? $"{space} 0x{address:X}" : space;
            // Dos zonas con el mismo nombre en sitios distintos: no se puede saber cuál es.
            found[name] = found.TryGetValue(name, out var other) && other != place ? "sitio dudoso" : place;
        }

        return found;
    }

    private SortedSet<ulong> StoredValues(string field)
    {
        var name = Encoding.ASCII.GetBytes(field);
        var values = new SortedSet<ulong>();
        for (var i = HeaderSize; i < _data.Length - 1; i++)
        {
            if (_data[i] != StoreCode) continue;
            var at = i + 1;
            if (Constant(ref at) is not { } value) continue;
            while (at < _data.Length && _data[at] == (byte)'^') at++;
            if (at + name.Length <= _data.Length && _data.AsSpan(at, name.Length).SequenceEqual(name)) values.Add(value);
        }

        return values;
    }

    private string? Name(ref int at)
    {
        while (at < _data.Length && _data[at] is (byte)'\\' or (byte)'^') at++;
        if (at + 4 > _data.Length) return null;
        var name = Encoding.ASCII.GetString(_data, at, 4);
        at += 4;
        return name.All(c => c is '_' or (>= 'A' and <= 'Z') or (>= '0' and <= '9')) ? name : null;
    }

    /// <summary>Número fijo de AML: cero, uno, o de uno a ocho bytes.</summary>
    private ulong? Constant(ref int at)
    {
        if (at >= _data.Length) return null;
        var code = _data[at++];
        if (code is 0 or 1) return code;
        var size = code switch { 0x0A => 1, 0x0B => 2, 0x0C => 4, 0x0E => 8, _ => 0 };
        if (size == 0 || at + size > _data.Length) return null;
        ulong value = 0;
        for (var i = 0; i < size; i++) value |= (ulong)_data[at++] << (8 * i);
        return value;
    }

    private (string Region, List<Field> Fields)? ReadField(int start)
    {
        var at = start;
        if (Length(ref at) is not { } size || start + size > _data.Length) return null;
        var end = start + size;
        if (Name(ref at) is not { } region) return null;
        // Un byte de opciones.
        at++;
        var fields = new List<Field>();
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
                    if (at + 4 >= end || Name(ref at) is not { } name || Length(ref at) is not { } bits) return null;
                    fields.Add(new Field(name, bit, bits));
                    bit += bits;
                    break;
            }
        }

        return at == end ? (region, fields) : null;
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
