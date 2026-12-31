using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;
using VentilOS.Core.Safety;

namespace VentilOS.App.ViewModels;

public sealed partial class SpeedKey(string id, string label, string about, Action<string> press) : ObservableObject
{
    public string Id { get; } = id;
    public string Label { get; } = label;
    public string About { get; } = about;

    [ObservableProperty] public partial bool IsPressed { get; set; }

    [RelayCommand] private void Press() => press(Id);
}

public sealed partial class TemperatureItem(string name) : ObservableObject
{
    public string Name { get; } = name;
    [ObservableProperty] public partial string Value { get; set; } = "–";
    [ObservableProperty] public partial string State { get; set; } = "";
    [ObservableProperty] public partial HeatLevel Level { get; set; }

    public bool IsWarm => Level == HeatLevel.Warm;
    public bool IsHot => Level == HeatLevel.Hot;

    partial void OnLevelChanged(HeatLevel value)
    {
        OnPropertyChanged(nameof(IsWarm));
        OnPropertyChanged(nameof(IsHot));
    }
}

public sealed partial class FanLine(string name) : ObservableObject
{
    public string Name { get; } = name;
    [ObservableProperty] public partial string Value { get; set; } = "–";
}

/// <summary>Comprueba con la persona que un ventilador responde.</summary>
public sealed partial class FanTest(ControlService service, FanDescriptor fan) : ObservableObject
{
    private double? _before;
    private double? _highest;

    public string Title => Texts.Format("test.title", service.FanName(fan));

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanStart))] public partial bool IsRunning { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanStart))] public partial bool IsAsking { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string Body { get; set; } = Texts.Get("test.body");
    public bool CanStart => !IsRunning && !IsAsking;

    [RelayCommand] private void Start()
    {
        _before = Status(service.State)?.Rpm;
        _highest = null;
        service.Identify(fan.Id);
    }

    [RelayCommand] private void Yes() => service.MarkTested(fan.Id);

    /// <summary>No se sabe qué mueve ese mando: se deja en automático.</summary>
    [RelayCommand] private void No() => service.SetPermission(fan.Id, false);

    [RelayCommand] private void Again()
    {
        IsAsking = false;
        Start();
    }

    public void Update(EngineState state)
    {
        var run = Status(state)?.Run;
        if (run is not null)
        {
            (IsRunning, IsAsking, Progress) = (true, false, run.Progress * 100);
            if (Status(state)?.Rpm is { } rpm) _highest = Math.Max(_highest ?? 0, rpm);
            Body = Texts.Get("test.running");
            return;
        }

        if (!IsRunning) return;
        IsRunning = false;
        var last = service.Events.LastOrDefault(e => e.TargetId == fan.Id && e.Code is EngineEventCode.RunFinished or EngineEventCode.RunAborted);
        IsAsking = last?.Code == EngineEventCode.RunFinished;
        Body = !IsAsking ? Texts.Get("test.aborted")
            : _before is { } from && _highest is { } to ? Texts.Format("test.ask.rpm", Wording.Number(from), Wording.Number(to))
            : Texts.Get("test.ask");
    }

    private FanStatus? Status(EngineState state) => state.Fans.FirstOrDefault(f => f.Fan.Id == fan.Id);
}

/// <summary>Pantalla principal: cómo está la computadora y las teclas de velocidad.</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    public const string DriverPage = "https://pawnio.eu/";
    public const string PowerSettings = "ms-settings:powersleep";

    // Solo para dibujar el giro cuando el equipo no informa porcentaje. No se muestra como dato.
    private const double TypicalTopRpm = 4500;
    private const int MaximumOtherFans = 3;
    private static readonly ComponentKind[] Shown = [ComponentKind.Cpu, ComponentKind.Gpu, ComponentKind.Memory, ComponentKind.Storage];

    private readonly ControlService _service;
    private readonly List<(TemperatureItem Item, string[] Sensors, ComponentKind Kind)> _temperatures = [];
    private readonly List<(FanLine Line, string Fan)> _others = [];
    private HeatLevel _overall;

    public HomeViewModel(ControlService service)
    {
        _service = service;
        Keys = [.. service.SpeedIds.Select(Key)];

        foreach (var kind in Shown)
        {
            var sensors = service.Sensors
                .Where(s => s is { Kind: SensorKind.Temperature, IsPrimary: true } && s.Component == kind).ToArray();
            // La RAM siempre aparece: si el equipo no la mide, se explica.
            if (sensors.Length == 0 && (kind != ComponentKind.Memory || service.Sensors.Count == 0)) continue;
            _temperatures.Add((new TemperatureItem(Texts.Get("component." + kind.ToString().ToLowerInvariant())),
                [.. sensors.Select(s => s.Id)], kind));
        }

        foreach (var fan in service.Fans.Skip(1).Take(MaximumOtherFans))
            _others.Add((new FanLine(service.FanName(fan)), fan.Id));
        var hidden = service.Fans.Count - 1 - MaximumOtherFans;
        MoreFans = hidden > 0 ? Texts.Format("home.more", hidden) : null;
        if (_service is { CanControl: true, UntestedFan: { } untested }) Test = new FanTest(service, untested);
        Update();
    }

    public IReadOnlyList<SpeedKey> Keys { get; }
    public IReadOnlyList<TemperatureItem> Temperatures => [.. _temperatures.Select(t => t.Item)];
    public IReadOnlyList<FanLine> OtherFans => [.. _others.Select(o => o.Line)];
    public bool HasOtherFans => _others.Count > 0;
    public bool HasTemperatures => _temperatures.Count > 0;
    public string? MoreFans { get; }

    /// <summary>Qué cambian las teclas cuando el equipo solo tiene los modos del fabricante.</summary>
    [ObservableProperty] public partial string? ModesNote { get; set; }

    public bool ShowKeys => _service is { CanControl: true, HasReadyFan: true };

    /// <summary>Un ventilador nuevo se sube primero al máximo, y solo se podrá bajar si se comprobó que obedece.</summary>
    public FanTest? Test { get; }
    public bool ShowTest => Test is not null;
    public bool ShowRestart => _service.Report is { NeedsRestart: true };
    public bool ShowConflict => _service.Report is { Conflicts.Count: > 0 };
    public string ConflictBody => Texts.Format("home.conflict.body", string.Join(", ", _service.Report?.Conflicts ?? []));
    public bool ShowPermission => _service is { CanControl: true, HasPermission: false };
    public bool ShowReadOnly => !_service.CanControl && _service.Link == FeedStatus.Connected;

    public bool IsWindows => _service.Setup is not null;
    public bool ShowActivate => _service.Link is FeedStatus.Unavailable or FeedStatus.Incompatible;
    public bool ShowDriver => _service.NeedsDriver;
    public string ActivateTitle => Texts.Get(_service.Link == FeedStatus.Incompatible ? "home.update.title" : "home.activate.title");
    [ObservableProperty] public partial string? ActivateProblem { get; set; }

    [RelayCommand] private async Task Activate()
    {
        ActivateProblem = null;
        if (_service.Setup is null) return;
        ActivateProblem = await _service.Setup.ActivateAsync() switch
        {
            SetupResult.Declined => Texts.Get("home.activate.declined"),
            SetupResult.Failed => Texts.Get("home.activate.failed"),
            _ => null,
        };
    }
    public string ReadOnlyTitle => Texts.Get(_service.Sensors.Count + _service.Fans.Count == 0
        ? "home.nothing.title"
        : "home.readonly.title");
    public string SupportText => Wording.Support(_service.Support.Reason);

    [ObservableProperty] public partial string Headline { get; set; } = "";
    [ObservableProperty] public partial string Pace { get; set; } = "";
    [ObservableProperty] public partial double Speed { get; set; }
    [ObservableProperty] public partial string? BigNumber { get; set; }
    [ObservableProperty] public partial string BigUnit { get; set; } = "";
    [ObservableProperty] public partial string FanName { get; set; } = "";
    [ObservableProperty] public partial string KeyAbout { get; set; } = "";
    [ObservableProperty] public partial bool IsStill { get; set; }
    [ObservableProperty] public partial string? AlertTitle { get; set; }
    [ObservableProperty] public partial string? AlertBody { get; set; }
    [ObservableProperty] public partial bool AlertIsSerious { get; set; }

    [RelayCommand] private void Allow() => _service.AskToControl();

    public void Update()
    {
        var state = _service.State;
        Test?.Update(state);
        IsStill = _service.Config.ReduceMotion;

        foreach (var (item, sensors, kind) in _temperatures)
        {
            var value = Hottest(state, sensors);
            item.Level = Wording.Level(kind, value, item.Level);
            item.Value = Wording.Temperature(value);
            item.State = sensors.Length == 0 ? Texts.Get(_service.NeedsDriver ? "component.needsdriver" : "component.memory.missing")
                : value is null && _service.NeedsDriver && kind == ComponentKind.Cpu ? Texts.Get("component.needsdriver") : Wording.Name(item.Level);
        }

        _overall = _temperatures.Where(t => t.Kind is ComponentKind.Cpu or ComponentKind.Gpu)
            .Select(t => t.Item.Level).DefaultIfEmpty(HeatLevel.Unknown).Max();
        if (state.IsCritical) _overall = HeatLevel.Hot;
        Headline = Texts.Get(_overall switch
        {
            HeatLevel.Cool => "home.cool",
            HeatLevel.Warm => "home.warm",
            HeatLevel.Hot => "home.hot",
            _ when _service.Link == FeedStatus.Connecting => "home.connecting",
            _ when ShowActivate => "home.off",
            _ => "home.unknown",
        });

        // Si un ventilador falla, el dibujo lo muestra a él en lugar del principal.
        var main = state.Fans.FirstOrDefault(f => f.IsStalled) ?? state.Fans.FirstOrDefault();
        Speed = main is { Mode: { } drawn, Rpm: null } ? DrawnSpeed(drawn) : main is null || main.Rpm == 0 ? 0 : main.Percent ?? Math.Clamp((main.Rpm ?? 0) / TypicalTopRpm * 100, 0, 100);
        Pace = _service.Link != FeedStatus.Connected ? "" : main is null ? Texts.Get("fan.none") : main.Mode is { } mode ? Texts.Get("fan.mode." + mode.ToString().ToLowerInvariant()) : Wording.FanPace(main.Percent, main.Rpm);
        FanName = main is null || state.Fans.Count == 1 ? "" : _service.FanName(main.Fan);
        (BigNumber, BigUnit) = main switch
        {
            { Rpm: { } rpm } => (Wording.Number(rpm), Texts.Get("home.rpm")),
            { Percent: { } percent } => ($"{Wording.Number(percent)} %", Texts.Get("home.percent")),
            _ => (null, ""),
        };

        foreach (var (line, id) in _others)
        {
            var fan = state.Fans.First(f => f.Fan.Id == id);
            line.Value = Reading(fan);
        }

        // Con modos se marca el que está puesto de verdad, también mientras se prueba o si se cambia con Fn + Q.
        var active = _service.UsesModes && main?.Mode is { } current ? IdOf(current) : _service.Config.ActiveProfileId;
        ModesNote = !_service.UsesModes ? null : Texts.Get(_service.MustTryModes ? "home.modes.untested" : "home.modes");
        foreach (var key in Keys) key.IsPressed = key.Id == active;
        KeyAbout = Keys.FirstOrDefault(k => k.IsPressed)?.About ?? Texts.Get("home.custom");

        UpdateAlert(state);
    }

    // Solo para dibujar el giro cuando no se conoce la velocidad.
    private static double DrawnSpeed(FanMode mode) => mode switch { FanMode.Quiet => 20, FanMode.Performance => 75, _ => 45 };

    private static string IdOf(FanMode mode) => mode switch
    {
        FanMode.Quiet => BuiltInProfiles.SilentId, FanMode.Performance => BuiltInProfiles.GamingId, _ => ControlService.AutomaticId,
    };

    public static string Reading(FanStatus fan) => fan switch
    {
        { Mode: { } mode, Rpm: { } rpm } => $"{Texts.Get("key." + IdOf(mode))}, {Wording.Number(rpm)} RPM",
        { Mode: { } mode } => Texts.Get("key." + IdOf(mode)),
        { Rpm: { } rpm } => $"{Wording.Number(rpm)} RPM",
        { Percent: { } percent } => $"{Wording.Number(percent)} %",
        _ => Texts.Get("level.none"),
    };

    private static double? Hottest(EngineState state, string[] sensors) => state.Sensors
        .Where(s => sensors.Contains(s.Sensor.Id) && s.Health == SensorHealth.Healthy).Max(s => s.Value);

    private void UpdateAlert(EngineState state)
    {
        (string Key, FanStatus? Fan, bool Serious)? alert =
            state.IsCritical ? (CriticalKey(), null, true)
            : state.Fans.FirstOrDefault(f => f.IsStalled) is { } stalled ? ("stalled", stalled, true)
            : state.Fans.FirstOrDefault(f => f.State == FanControlState.Faulted) is { } faulted ? ("fault", faulted, false)
            : state.Fans.Any(f => f.State == FanControlState.SafeMode) ? ("safe", null, false)
            : null;

        AlertTitle = alert is null ? null : Texts.Get($"alert.{alert.Value.Key}.title");
        AlertBody = alert is null ? null : Texts.Format($"alert.{alert.Value.Key}.body",
            alert.Value.Fan is { } fan ? _service.FanName(fan.Fan) : "");
        AlertIsSerious = alert?.Serious ?? false;
    }

    /// <summary>Solo se dice que los ventiladores van al máximo si el programa los está moviendo.</summary>
    private string CriticalKey() => !_service.CanControl || !_service.HasPermission ? "hot" : _service.UsesModes ? "hot.modes" : "critical";

    private SpeedKey Key(string id)
    {
        var about = $"key.{id}.about";
        return new(id, Texts.Get("key." + id), Texts.Get(_service.UsesModes && Texts.Has(about + ".modes") ? about + ".modes" : about), _service.Apply);
    }
}
