namespace VentilOS.Core.Hardware;

public enum SensorKind { Temperature, Load, Power }

public enum ComponentKind { Cpu, Gpu, Memory, Storage, Motherboard, Battery, Other }

/// <param name="IsPrimary">Sensor representativo del componente, por ejemplo el paquete del procesador.</param>
public sealed record SensorDescriptor(
    string Id, string Name, SensorKind Kind, ComponentKind Component, bool IsPrimary = false);

/// <param name="Timestamp">Momento en que el hardware entregó el valor, no en que se consultó.</param>
public sealed record SensorReading(double? Value, DateTimeOffset Timestamp);

public enum FanKind { Fan, Pump }

/// <param name="IsControllable">El equipo permite cambiar la velocidad.</param>
/// <param name="CanRestore">Se conoce cómo devolver el control al firmware. Sin esto no se permite controlar.</param>
/// <param name="ReportsRpm">Falso cuando el equipo solo informa porcentaje. Nunca se inventan RPM.</param>
/// <param name="MinimumSafePercent">Velocidad más baja que mantiene girando el ventilador.</param>
/// <param name="NeedsTest">El usuario debe comprobar que responde antes de dejarlo bajar.</param>
public sealed record FanDescriptor(
    string Id, string Name, FanKind Kind, bool IsControllable, bool CanRestore, bool ReportsRpm,
    double MinimumSafePercent, bool NeedsTest = false);

public sealed record FanReading(double? Rpm, double? Percent);

public sealed record HardwareSnapshot(
    DateTimeOffset Timestamp,
    IReadOnlyDictionary<string, SensorReading> Sensors,
    IReadOnlyDictionary<string, FanReading> Fans);
