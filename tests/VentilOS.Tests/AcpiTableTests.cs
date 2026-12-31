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

    [Fact]
    public void Broken_tables_never_crash()
    {
        var good = Table(Chip());
        Assert.Null(AcpiTable.Read(null));
        Assert.Null(AcpiTable.Read(good[..^1]));
        var random = new Random(3);
        for (var i = 0; i < 5000; i++)
        {
            var bad = good.ToArray();
            for (var n = 0; n < 4; n++) bad[random.Next(36, bad.Length)] = (byte)random.Next(256);
            AcpiTable.Read(bad)!.Registers(Names);
        }
    }

    /// <summary>En la máquina de GitHub comprueba que Windows entrega la tabla de verdad.</summary>
    [Fact]
    public void Windows_hands_over_the_real_table()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.NotNull(Firmware.ReadDsdt());
    }
}
