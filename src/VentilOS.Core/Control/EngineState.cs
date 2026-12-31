using VentilOS.Core.Hardware;
using VentilOS.Core.Safety;

namespace VentilOS.Core.Control;

public enum EngineEventCode
{
    ReadFailed, SafeModeEntered, SafeModeExited, CriticalEntered, CriticalExited,
    FanStalled, FanRecovered, FanSpeedUnknown, WriteFailed, FanFaulted, RestoreFailed,
    ManualChangeReverted, Suspended, Resumed,
    RunStarted, RunFinished, RunAborted,
}

public sealed record EngineEvent(DateTimeOffset Timestamp, EngineEventCode Code, string? TargetId = null, double? Value = null);

public enum FanControlState { ReadOnly, Firmware, Controlled, AwaitingConfirmation, SafeMode, Critical, Faulted }

/// <param name="Rpm">Null si el equipo no informa RPM.</param>
/// <param name="CommandedPercent">Velocidad ordenada por el programa, o null si manda el firmware.</param>
/// <param name="Mode">Modo del fabricante, solo si el ventilador los tiene.</param>
public sealed record FanStatus(
    FanDescriptor Fan, double? Rpm, double? Percent, double? CommandedPercent,
    FanControlState State, bool IsStalled, TimeSpan? ConfirmationRemaining, FanRunStatus? Run = null, FanMode? Mode = null);

public sealed record SensorStatus(SensorDescriptor Sensor, double? Value, SensorHealth Health, SensorStatistics? Statistics);

public sealed record EngineState(
    DateTimeOffset Timestamp, IReadOnlyList<SensorStatus> Sensors, IReadOnlyList<FanStatus> Fans,
    bool IsCritical, bool IsSuspended);

public enum CommandResult { Accepted, UnknownFan, ReadOnlyFan, NoSafeRestore, ConsentRequired, UnknownSensor, Suspended, TestRequired, TooHot, NotSupported }
