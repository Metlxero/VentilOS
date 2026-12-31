using VentilOS.Core.Hardware;

namespace VentilOS.Core.Ipc;

/// <summary>El equipo real visto desde la aplicación. Solo permite leer.</summary>
public sealed class FeedHardware(FeedClient client, HardwareReport? report) : IHardwareProvider
{
    private static readonly HardwareSnapshot Nothing = new(DateTimeOffset.MinValue,
        new Dictionary<string, SensorReading>(), new Dictionary<string, FanReading>());

    public string Name => "Servicio de lectura";
    public IReadOnlyList<SensorDescriptor> Sensors => report?.Sensors ?? [];
    public IReadOnlyList<FanDescriptor> Fans => report?.Fans ?? [];

    public HardwareSnapshot Read() =>
        client.State is { } state && ReferenceEquals(state.Report, report) && state.Snapshot is { } snapshot ? snapshot : Nothing;

    public void SetFanPercent(string fanId, double percent) => throw new NotSupportedException("Esta versión solo lee.");

    public void RestoreAutomatic(string fanId) => throw new NotSupportedException("Esta versión solo lee.");
}
