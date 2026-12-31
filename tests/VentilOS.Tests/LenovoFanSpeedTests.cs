using System.Buffers.Binary;
using System.Text;
using VentilOS.Core.Laptops;

namespace VentilOS.Tests;

public class LenovoFanSpeedTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch.AddDays(1);
    private static readonly BatteryFacts Windows = new(71_000, 15_400);

    private static byte[] Size(int value) => value < 0x40 ? [(byte)value] : [(byte)(0x40 | (value & 0xF)), (byte)(value >> 4)];

    /// <summary>Los mismos campos y sitios que declara la Yoga 7 14ITL5: FANS 0x06, B1FV 0xC6 y B1FC 0xCC.</summary>
    private static AcpiTable Firmware(int speedBits = 8, string speed = "FANS")
    {
        (string? Name, int Bits)[] fields = [(null, 6 * 8), (speed, speedBits), (null, 0xC6 * 8 - 6 * 8 - speedBits), ("B1FV", 16), ("B1DV", 16), ("B1DC", 16), ("B1FC", 16)];
        byte[] body = [.. "ERAX"u8, 0x11, .. fields.SelectMany(f => (byte[])[.. f.Name is null ? [0] : Encoding.ASCII.GetBytes(f.Name), .. Size(f.Bits)])];
        byte[] data = [.. "DSDT"u8, .. new byte[32], 0x5B, 0x81, .. Size(body.Length + 1), .. body];
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), data.Length);
        return AcpiTable.Read(data)!;
    }

    private sealed class Chip
    {
        public readonly byte[] Memory = new byte[256];
        public readonly Queue<byte> Noise = [];
        public bool Gone;

        public Chip()
        {
            Memory[6] = 28;
            BinaryPrimitives.WriteUInt16LittleEndian(Memory.AsSpan(0xC6), 15_380);
            BinaryPrimitives.WriteUInt16LittleEndian(Memory.AsSpan(0xCC), 7_100);
        }

        public byte Read(byte register) => Gone ? throw new IOException("ocupado")
            : register == 6 && Noise.TryDequeue(out var wrong) ? wrong : Memory[register];
    }

    private static (LenovoFanSpeed, Chip) Confirmed()
    {
        var chip = new Chip();
        var speed = LenovoFanSpeed.Find(Firmware(), chip.Read)!;
        speed.Confirm(Windows);
        return (speed, chip);
    }

    [Fact]
    public void Speed_is_shown_once_the_battery_agrees()
    {
        var (speed, chip) = Confirmed();
        Assert.True(speed.IsConfirmed);
        Assert.Null(speed.Rpm);
        speed.Poll(Start);
        Assert.Equal(2800, speed.Rpm);
        chip.Memory[6] = 0;
        speed.Poll(Start.AddSeconds(1));
        Assert.Equal(2800, speed.Rpm);
        speed.Poll(Start.AddSeconds(4));
        Assert.Equal(0, speed.Rpm);
        Assert.Contains("71000 y 71000 mWh", speed.Facts);
    }

    [Theory]
    [InlineData(60_000, 15_400)]
    [InlineData(71_000, 11_000)]
    [InlineData(0, 0)]
    public void Another_battery_means_another_memory(double charge, double voltage)
    {
        var chip = new Chip();
        var speed = LenovoFanSpeed.Find(Firmware(), chip.Read)!;
        for (var i = 0; i < 5; i++)
        {
            Assert.False(speed.IsRejected);
            speed.Confirm(new BatteryFacts(charge, voltage));
        }

        Assert.True(speed.IsRejected);
        speed.Confirm(Windows);
        speed.Poll(Start);
        Assert.False(speed.IsConfirmed);
        Assert.Null(speed.Rpm);
    }

    [Fact]
    public void Empty_chip_or_missing_battery_confirm_nothing()
    {
        var chip = new Chip();
        Array.Clear(chip.Memory);
        var speed = LenovoFanSpeed.Find(Firmware(), chip.Read)!;
        speed.Confirm(new BatteryFacts(0, 0));
        speed.Confirm(null);
        chip.Gone = true;
        speed.Confirm(Windows);
        Assert.False(speed.IsConfirmed);
    }

    [Fact]
    public void Garbled_or_impossible_readings_are_dropped()
    {
        var (speed, chip) = Confirmed();
        chip.Noise.Enqueue(200);
        speed.Poll(Start);
        Assert.Equal(2800, speed.Rpm);

        chip.Memory[6] = 255;
        speed.Poll(Start.AddSeconds(5));
        Assert.Null(speed.Rpm);

        chip.Memory[6] = 30;
        foreach (byte wrong in new byte[] { 1, 2, 3, 4 }) chip.Noise.Enqueue(wrong);
        Assert.Throws<IOException>(() => speed.Poll(Start.AddSeconds(10)));
        Assert.Null(speed.Rpm);
        speed.Poll(Start.AddSeconds(15));
        Assert.Equal(3000, speed.Rpm);

        chip.Gone = true;
        Assert.Throws<IOException>(() => speed.Poll(Start.AddSeconds(20)));
        Assert.Null(speed.Rpm);
    }

    [Fact]
    public void Firmware_must_declare_the_fields_as_expected()
    {
        var chip = new Chip();
        Assert.NotNull(LenovoFanSpeed.Find(Firmware(), chip.Read));
        Assert.Null(LenovoFanSpeed.Find(null, chip.Read));
        Assert.Null(LenovoFanSpeed.Find(Firmware(speedBits: 16), chip.Read));
        Assert.Null(LenovoFanSpeed.Find(Firmware(speed: "OTRO"), chip.Read));
    }

    [Fact]
    public void Battery_is_asked_every_half_minute_until_it_is_settled()
    {
        var chip = new Chip();
        var speed = LenovoFanSpeed.Find(Firmware(), chip.Read)!;
        Assert.True(speed.WantsBattery(Start));
        Assert.False(speed.WantsBattery(Start.AddSeconds(5)));
        Assert.True(speed.WantsBattery(Start.AddSeconds(31)));
        speed.Confirm(Windows);
        Assert.False(speed.WantsBattery(Start.AddMinutes(5)));
    }
}
