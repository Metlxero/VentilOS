using System.Buffers.Binary;
using System.Text;
using VentilOS.Core.Laptops;
using VentilOS.Windows;

namespace VentilOS.Tests;

public class AcpiTableTests
{
    private static readonly string[] Names = ["CRZN", "TEMP", "FRDC", "FTGC"];

    private static byte[] Size(int value) => value < 0x40 ? [(byte)value] : [(byte)(0x40 | (value & 0xF)), (byte)(value >> 4)];

    /// <param name="fields">Nombre y bits. Sin nombre es un hueco.</param>
    private static byte[] Field(params (string? Name, int Bits)[] fields)
    {
        byte[] body = [.. "ECRM"u8, 0x01, .. fields.SelectMany(f => (byte[])[.. f.Name is null ? [0] : Encoding.ASCII.GetBytes(f.Name), .. Size(f.Bits)])];
        // El tamaño se cuenta a sí mismo.
        var size = body.Length + 1 < 0x40 ? Size(body.Length + 1) : Size(body.Length + 2);
        return [0x5B, 0x81, .. size, .. body];
    }

    private static byte[] Table(params byte[][] blocks)
    {
        byte[] data = [.. "DSDT"u8, 0, 0, 0, 0, 1, 0, .. "HPQOEM"u8, .. "167E    "u8, .. new byte[12], .. blocks.SelectMany(b => b)];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), data.Length);
        return data;
    }

    private static byte[] Chip(int gap = 0x22) => Field((null, gap * 8), ("CRZN", 8), ("THTA", 8), ("HYST", 8), ("CRIT", 8), ("TEMP", 8), (null, 7 * 8), ("FRDC", 8), ("FTGC", 8));

    [Fact]
    public void Finds_the_register_of_each_field()
    {
        var table = AcpiTable.Read(Table(Field(("OTRO", 8)), Chip()))!;
        Assert.Equal("167E", table.Id);
        Assert.Equal(new Dictionary<string, byte> { ["CRZN"] = 34, ["TEMP"] = 38, ["FRDC"] = 46, ["FTGC"] = 47 }, table.Registers(Names));
    }

    [Fact]
    public void Missing_partial_or_contradicting_fields_are_not_trusted()
    {
        Assert.Null(AcpiTable.Read(Table(Field(("CRZN", 8), ("TEMP", 8))))!.Registers(Names));
        Assert.Null(AcpiTable.Read(Table(Field(("CRZN", 4), ("TEMP", 8), ("FRDC", 8), ("FTGC", 8))))!.Registers(Names));
        Assert.Null(AcpiTable.Read(Table(Chip(), Chip(0x10)))!.Registers(Names));
        Assert.NotNull(AcpiTable.Read(Table(Chip(), Chip()))!.Registers(Names));
    }

    private static byte[] Region(string name, byte space, params byte[] address) =>
        [0x5B, 0x80, .. Encoding.ASCII.GetBytes(name), space, .. address, 0x0A, 0xFF];

    [Fact]
    public void Describes_where_an_unknown_laptop_keeps_its_fan()
    {
        var table = AcpiTable.Read(Table(
            Region("ECRM", 0, 0x0C, 0x00, 0x04, 0x0B, 0xFE),
            Field((null, 6 * 8), ("FANS", 8), ("BUSG", 1), ("BLEG", 3), (null, 4), ("FCMO", 8)),
            // Lo que escribe el firmware: FCMO = 0, FCMO = 4 y, en otro campo, 9.
            [0x70, 0x00, .. "FCMO"u8], [0x70, 0x0A, 0x04, .. "FCMO"u8], [0x70, 0x0A, 0x09, .. "OTRO"u8]))!;
        Assert.Equal(["Mapa ECRM, memoria 0xFE0B0400: FANS 06, BUSG 07.0/1, BLEG 07.1/3, FCMO 08", "El firmware escribe en FCMO: 0, 4"], table.FanMap());
    }

    [Fact]
    public void The_map_skips_what_is_not_about_the_fan()
    {
        // Memoria sin nada de ventiladores, y campos de una zona que no se declara.
        Assert.Empty(AcpiTable.Read(Table(Region("ECRM", 0, 0x00), Field(("OTRO", 8))))!.FanMap());
        Assert.Empty(AcpiTable.Read(Table(Field(("FANS", 8))))!.FanMap());
        // El chip se muestra siempre: su dato puede tener cualquier nombre.
        Assert.Equal(["Mapa ECRM, chip 0x0: OTRO 00"], AcpiTable.Read(Table(Region("ECRM", 3, 0x00), Field(("OTRO", 8))))!.FanMap());
        Assert.Equal(["Mapa ECRM, sitio dudoso: FANS 00"],
            AcpiTable.Read(Table(Region("ECRM", 0, 0x00), Region("ECRM", 0, 0x01), Field(("FANS", 8))))!.FanMap());
    }

    [Fact]
    public void Broken_tables_never_crash()
    {
        var good = Table(Region("ECRM", 3, 0x00), Chip(), [0x70, 0x01, .. "FTGC"u8]);
        Assert.Null(AcpiTable.Read(null));
        Assert.Null(AcpiTable.Read(good[..^1]));
        var random = new Random(3);
        for (var i = 0; i < 5000; i++)
        {
            var bad = good.ToArray();
            for (var n = 0; n < 4; n++) bad[random.Next(36, bad.Length)] = (byte)random.Next(256);
            AcpiTable.Read(bad)!.Registers(Names);
            AcpiTable.Read(bad)!.FanMap();
        }
    }

    /// <summary>En la máquina de GitHub comprueba que Windows entrega la tabla de verdad.</summary>
    [Fact]
    public void Windows_hands_over_the_real_table()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.NotNull(Firmware.ReadDsdt());
    }

    /// <summary>En la máquina de GitHub hace las consultas de verdad.</summary>
    [Fact]
    public void Windows_answers_the_survey()
    {
        if (!OperatingSystem.IsWindows()) return;
        var lines = Survey.Run(Firmware.ReadDsdt(), "LENOVO", disks: true);
        Assert.Contains(lines, l => l.StartsWith("WMI: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.StartsWith("Disco según Windows: ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("Sin respuesta", StringComparison.Ordinal));
    }
}
