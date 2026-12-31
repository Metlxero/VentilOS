using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Safety;

namespace VentilOS.App.ViewModels;

public sealed record ProfileChoice(string Id, string Name, bool CanDelete);

public sealed record MixChoice(MixMode Mode, string Name);

public sealed partial class SourceChoice(string id, string name) : ObservableObject
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    [ObservableProperty] public partial bool IsChosen { get; set; }
    [ObservableProperty] public partial decimal? Weight { get; set; } = 1;
    [ObservableProperty] public partial bool ShowWeight { get; set; }
}

public sealed partial class SensorRow(string name, string unit) : ObservableObject
{
    public string Name { get; } = name;
    [ObservableProperty] public partial string Now { get; set; } = "–";
    [ObservableProperty] public partial string Lowest { get; set; } = "–";
    [ObservableProperty] public partial string Highest { get; set; } = "–";
    [ObservableProperty] public partial string? Problem { get; set; }

    public void Update(SensorStatus status)
    {
        string Show(double? value) => value is { } v ? $"{v.ToString(unit == "W" ? "0.0" : "0", Texts.Culture)} {unit}" : "–";
        Now = Show(status.Value);
        Lowest = Show(status.Statistics?.Minimum);
        Highest = Show(status.Statistics?.Maximum);
        Problem = status.Health switch
        {
            SensorHealth.Healthy => null,
            SensorHealth.Stale => Texts.Get("health.stale"),
            SensorHealth.Impossible => Texts.Get("health.impossible"),
            SensorHealth.Frozen => Texts.Get("health.frozen"),
            _ => Texts.Get("health.missing"),
        };
    }
}

/// <summary>Un ventilador en la pantalla de detalles. Los cambios se quedan aquí hasta pulsar Probar.</summary>
public sealed partial class FanEditor : ObservableObject
{
    private static readonly IReadOnlyList<CurvePoint> DefaultCurve = [new(40, 30), new(55, 45), new(70, 70), new(82, 100)];

    private readonly ControlService _service;
    private readonly FanDescriptor _fan;
    private string? _measured;

    public FanEditor(ControlService service, FanDescriptor fan)
    {
        _service = service;
        _fan = fan;
        Name = service.FanName(fan);
        IsPump = fan.Kind == FanKind.Pump;
        IsAllowed = service.Config.ControlledFans.Contains(fan.Id);
        Sources = [.. service.Sensors.Where(s => s.Kind == SensorKind.Temperature)
            .Select(s => new SourceChoice(s.Id, service.SensorName(s)) { IsChosen = s is { IsPrimary: true, Component: ComponentKind.Cpu } })];
        Mixes = [new(MixMode.Maximum, Texts.Get("mix.maximum")), new(MixMode.Average, Texts.Get("mix.average")), new(MixMode.Weighted, Texts.Get("mix.weighted"))];
        Mix = Mixes[0];
        Load(service.SettingOf(fan.Id));
        foreach (var source in Sources)
            source.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SourceChoice.IsChosen)) RefreshSources();
            };
        RefreshSources();
    }

    public string Id => _fan.Id;
    public IReadOnlyList<SourceChoice> Sources { get; }
    public IReadOnlyList<MixChoice> Mixes { get; }

    public bool CanControl => _service.CanControl && _fan is { IsControllable: true, CanRestore: true };
    public string? Notice => _fan switch
    {
        { IsControllable: true, CanRestore: false } => Texts.Get("details.norestore"),
        _ when !CanControl => Texts.Get("details.readonly"),
        { Kind: FanKind.Pump } => Texts.Get("details.pump"),
        _ => null,
    };

    public double Floor => _fan.Kind == FanKind.Pump
        ? Math.Max(_fan.MinimumSafePercent, SafetyOptions.MinimumPumpPercent)
        : _fan.MinimumSafePercent;
    public string FloorText => Texts.Format("details.floor", Floor);

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial string Reading { get; set; } = "–";
    [ObservableProperty] public partial bool IsAllowed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAutomatic), nameof(IsFixed), nameof(IsCurve), nameof(IsQuiet), nameof(UsesSensors))]
    public partial string Mode { get; set; } = "automatic";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PercentText))] public partial double Percent { get; set; } = 50;
    [ObservableProperty] public partial IReadOnlyList<CurvePoint> Points { get; set; } = DefaultCurve;
    [ObservableProperty] public partial MixChoice Mix { get; set; }
    [ObservableProperty] public partial bool ShowMix { get; set; }
    [ObservableProperty] public partial decimal? Hysteresis { get; set; } = 3;
    [ObservableProperty] public partial decimal? RampUp { get; set; } = 10;
    [ObservableProperty] public partial decimal? RampDown { get; set; } = 4;
    [ObservableProperty] public partial double? Temperature { get; set; }
    [ObservableProperty] public partial string? Problem { get; set; }

    public bool IsAutomatic { get => Mode == "automatic"; set { if (value) Mode = "automatic"; } }
    public bool IsFixed { get => Mode == "fixed"; set { if (value) Mode = "fixed"; } }
    public bool IsCurve { get => Mode == "curve"; set { if (value) Mode = "curve"; } }
    public bool IsQuiet { get => Mode == "quiet"; set { if (value) Mode = "quiet"; } }
    public bool UsesSensors => IsCurve || IsQuiet;
    public double LowestLimit => QuietSetting.LowestLimit;
    public double HighestLimit => QuietSetting.HighestLimit;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LimitText))] public partial double Limit { get; set; } = 70;
    public string LimitText => $"{Limit:0} °C";

    /// <summary>Se puede ajustar: hay permiso y ya se comprobó que responde.</summary>
    public bool CanAdjust => IsAllowed && !_service.NeedsTest(_fan.Id);
    public bool NeedsTest => IsAllowed && _service.NeedsTest(_fan.Id);
    public bool CanMeasure => CanAdjust && _fan is { ReportsRpm: true, Kind: not FanKind.Pump };
    public string? MeasuredText => _service.Plan.Setups.GetValueOrDefault(_fan.Id)?.Measurement is { } m
        ? Texts.Format("details.measured", Wording.Number(m.StartPercent), Wording.Number(m.MaximumRpm)) : null;

    [ObservableProperty] public partial bool IsPump { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle))] public partial bool IsRunning { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    public bool IsIdle => !IsRunning;

    partial void OnIsPumpChanged(bool value)
    {
        if (value != (_fan.Kind == FanKind.Pump)) _service.SetSetup(_fan.Id, s => s with { IsPump = value });
    }

    [RelayCommand] private void Identify() => _service.Identify(_fan.Id);
    [RelayCommand] private void Measure() => _service.Measure(_fan.Id);
    [RelayCommand] private void Stop() => _service.StopRun(_fan.Id);

    public string PercentText => $"{Percent:0} %";

    partial void OnMixChanged(MixChoice value) => RefreshSources();

    partial void OnIsAllowedChanged(bool value)
    {
        if (value != _service.Config.ControlledFans.Contains(_fan.Id)) _service.SetPermission(_fan.Id, value);
    }

    [RelayCommand] private void Rename()
    {
        _service.RenameFan(_fan.Id, Name);
        Name = _service.FanName(_fan);
    }

    [RelayCommand] private void Try()
    {
        if (Build() is not { } setting) return;
        Problem = null;
        _service.Try(_fan.Id, setting);
    }

    public void Update(EngineState state)
    {
        var status = state.Fans.First(f => f.Fan.Id == _fan.Id);
        Reading = HomeViewModel.Reading(status);
        (IsRunning, Progress) = (status.Run is not null, (status.Run?.Progress ?? 0) * 100);
        if (_measured != MeasuredText)
        {
            _measured = MeasuredText;
            OnPropertyChanged(nameof(MeasuredText));
        }

        Temperature = BuildMix()?.Evaluate(id => state.Sensors.FirstOrDefault(s => s.Sensor.Id == id)?.Value);
    }

    public void Load(FanSetting setting)
    {
        switch (setting)
        {
            case FixedSetting manual:
                (Mode, Percent) = ("fixed", Math.Max(Floor, manual.Percent));
                break;
            case CurveSetting curve:
                Mode = "curve";
                Points = curve.Curve.Points;
                Choose(curve.Source);
                (Hysteresis, RampUp, RampDown) = ((decimal)curve.Hysteresis, (decimal)curve.RampUp, (decimal)curve.RampDown);
                break;
            case QuietSetting quiet:
                (Mode, Limit) = ("quiet", quiet.Limit);
                Choose(quiet.Source);
                break;
            default:
                Mode = "automatic";
                break;
        }
    }

    private void Choose(SensorMix mix)
    {
        Mix = Mixes.First(m => m.Mode == mix.Mode);
        foreach (var source in Sources)
        {
            var input = mix.Inputs.FirstOrDefault(i => i.SensorId == source.Id);
            source.IsChosen = input is not null;
            source.Weight = (decimal)(input?.Weight ?? 1);
        }
    }

    private FanSetting? Build()
    {
        if (IsAutomatic) return AutomaticSetting.Instance;
        if (IsFixed) return new FixedSetting(Math.Round(Math.Clamp(Percent, Floor, 100)));
        if (BuildMix() is { } mix)
            return IsQuiet ? new QuietSetting(Math.Round(Limit), mix) : new CurveSetting(new FanCurve(Points), mix, (double)(Hysteresis ?? 3), (double)(RampUp ?? 10), (double)(RampDown ?? 4));
        Problem = Texts.Get("details.pick");
        return null;
    }

    private SensorMix? BuildMix()
    {
        var inputs = Sources.Where(s => s.IsChosen).Select(s => new MixInput(s.Id, (double)Math.Max(0.1m, s.Weight ?? 1))).ToArray();
        return inputs.Length == 0 ? null : new SensorMix(Mix.Mode, inputs);
    }

    private void RefreshSources()
    {
        ShowMix = Sources.Count(s => s.IsChosen) > 1;
        foreach (var source in Sources) source.ShowWeight = ShowMix && source.IsChosen && Mix.Mode == MixMode.Weighted;
        if (Sources.Any(s => s.IsChosen)) Problem = null;
    }
}

public sealed partial class DetailsViewModel : ObservableObject
{
    private readonly ControlService _service;
    private readonly List<(SensorRow Row, string Id)> _sensors;
    private bool _loading;

    public DetailsViewModel(ControlService service, string? selectedFan)
    {
        _service = service;
        Fans = [.. service.Fans.Select(f => new FanEditor(service, f))];
        SelectedFan = Fans.FirstOrDefault(f => f.Id == selectedFan) ?? Fans.FirstOrDefault();
        _sensors = [.. service.Sensors.Select(s => (
            new SensorRow(service.SensorName(s), s.Kind switch { SensorKind.Temperature => "°C", SensorKind.Power => "W", _ => "%" }), s.Id))];
        LoadProfiles();
        Update();
    }

    public IReadOnlyList<FanEditor> Fans { get; }
    public IReadOnlyList<SensorRow> Sensors => [.. _sensors.Select(s => s.Row)];
    public bool HasFans => Fans.Count > 0;
    public bool HasNoFans => !HasFans;
    public bool HasNoSensors => _sensors.Count == 0;
    public bool CanUseProfiles => _service is { CanControl: true, HasPermission: true };

    [ObservableProperty] public partial FanEditor? SelectedFan { get; set; }
    [ObservableProperty] public partial IReadOnlyList<ProfileChoice> Profiles { get; set; } = [];
    [ObservableProperty] public partial ProfileChoice? SelectedProfile { get; set; }

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveProfileCommand))]
    public partial string NewProfileName { get; set; } = "";

    public bool CanDelete => SelectedProfile?.CanDelete ?? false;

    partial void OnSelectedProfileChanged(ProfileChoice? value)
    {
        OnPropertyChanged(nameof(CanDelete));
        if (_loading || value is null || value.Id == _service.Config.ActiveProfileId) return;
        _service.Apply(value.Id);
        ReloadFans();
    }

    [RelayCommand(CanExecute = nameof(CanSaveProfile))] private void SaveProfile() => _service.SaveProfile(NewProfileName);
    private bool CanSaveProfile() => !string.IsNullOrWhiteSpace(NewProfileName);

    [RelayCommand] private void DeleteProfile()
    {
        if (SelectedProfile is { CanDelete: true } profile) _service.DeleteProfile(profile.Id);
    }

    public void ReloadFans()
    {
        foreach (var fan in Fans) fan.Load(_service.SettingOf(fan.Id));
    }

    public void Update()
    {
        foreach (var (row, id) in _sensors) row.Update(_service.State.Sensors.First(s => s.Sensor.Id == id));
        foreach (var fan in Fans) fan.Update(_service.State);
        if (SelectedProfile?.Id != _service.Config.ActiveProfileId) LoadProfiles();
    }

    private void LoadProfiles()
    {
        _loading = true;
        string[] builtIn = [ControlService.AutomaticId, BuiltInProfiles.SilentId, BuiltInProfiles.BalancedId, BuiltInProfiles.GamingId, BuiltInProfiles.MaximumId];
        var choices = builtIn.Select(id => new ProfileChoice(id, Texts.Get("key." + id), false)).ToList();
        if (_service.Config.ActiveProfileId == ControlService.CustomId)
            choices.Add(new(ControlService.CustomId, Texts.Get("details.custom"), false));
        choices.AddRange(_service.CustomProfiles.Select(p => new ProfileChoice(p.Id, p.Name, true)));
        Profiles = choices;
        SelectedProfile = choices.FirstOrDefault(c => c.Id == _service.Config.ActiveProfileId);
        _loading = false;
    }
}
