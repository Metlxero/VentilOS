using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core;
using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Ipc;

namespace VentilOS.App.ViewModels;

public enum Section { Home, Details, History, Settings }

public sealed partial class WelcomeViewModel(ControlService service) : ObservableObject
{
    public string Machine => Texts.Format("welcome.machine", Wording.MachineName(service.Machine));
    public string About => Texts.Get(service.CanControl ? "welcome.can" : "welcome.cannot");
    public string Title => Texts.Get(CanControl ? "welcome.title" : "welcome.title.read");
    public string SupportText => Wording.Support(service.Support.Reason);
    public bool CanControl => service.CanControl;
    public bool CannotControl => !CanControl;

    [RelayCommand] private void Allow() => service.AskToControl();
    [RelayCommand] private void Look() => service.CompleteSetup(allow: false);
}

public sealed partial class ShellViewModel : ObservableObject, IDisposable
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasUpdate))] public partial UpdateViewModel? Update { get; set; }
    public bool HasUpdate => Update is not null;

    private readonly ControlService _service;
    private readonly Companion _companion;
    private readonly Action<string> _changeLanguage;
    private readonly Action<ThemePreference> _changeTheme;
    private string? _trialFan;

    public ShellViewModel(ControlService service, Action<string> changeLanguage, Action<ThemePreference> changeTheme, Companion companion, Section page = Section.Home)
    {
        _companion = companion;
        _service = service;
        _changeLanguage = changeLanguage;
        _changeTheme = changeTheme;
        if (service.Simulation is not null) Simulator = new SimulatorViewModel(service);
        Page = page;
        service.Updated += Refresh;
        service.Restructured += Rebuild;
        service.Refused += Explain;
        Rebuild();
    }

    public string Title => AppInfo.Name;
    public SimulatorViewModel? Simulator { get; }
    public bool HasSimulator => Simulator is not null;

    [ObservableProperty] public partial object? Content { get; set; }
    [ObservableProperty] public partial bool ShowNavigation { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome), nameof(IsDetails), nameof(IsHistory), nameof(IsSettings))]
    public partial Section Page { get; set; }

    [ObservableProperty] public partial bool IsTrying { get; set; }
    [ObservableProperty] public partial string TrialTitle { get; set; } = "";
    [ObservableProperty] public partial string TrialBody { get; set; } = "";

    public bool IsHome { get => Page == Section.Home; set { if (value) Page = Section.Home; } }
    public bool IsDetails { get => Page == Section.Details; set { if (value) Page = Section.Details; } }
    public bool IsHistory { get => Page == Section.History; set { if (value) Page = Section.History; } }
    public bool IsSettings { get => Page == Section.Settings; set { if (value) Page = Section.Settings; } }

    /// <summary>Por qué no se hizo lo último que se pidió.</summary>
    [ObservableProperty] public partial string? Refusal { get; set; }

    [RelayCommand] private void CloseRefusal() => Refusal = null;

    private void Explain(CommandResult result) => Refusal = Wording.Refusal(result);

    partial void OnPageChanged(Section value)
    {
        Refusal = null;
        Rebuild();
    }

    [RelayCommand] private void Keep()
    {
        if (_trialFan is { } fan) _service.Keep(fan);
    }

    [RelayCommand] private void Undo()
    {
        if (_trialFan is { } fan) _service.Undo(fan);
        (Content as DetailsViewModel)?.ReloadFans();
    }

    public void Dispose()
    {
        _service.Updated -= Refresh;
        _service.Restructured -= Rebuild;
        _service.Refused -= Explain;
    }

    private void Rebuild()
    {
        var selected = (Content as DetailsViewModel)?.SelectedFan?.Id;
        // La bienvenida espera a conocer el equipo. Sin conexión, Inicio explica cómo activarla.
        ShowNavigation = !_service.IsReviewing && (_service.Config.SetupCompleted || _service.Link != FeedStatus.Connected);
        Content = _service.IsReviewing ? new ReviewViewModel(_service) : !ShowNavigation ? new WelcomeViewModel(_service)
            : Page switch
            {
                Section.Details => new DetailsViewModel(_service, selected),
                Section.History => new HistoryViewModel(_service, _companion),
                Section.Settings => new SettingsViewModel(_service, _companion, _changeLanguage, _changeTheme),
                _ => new HomeViewModel(_service),
            };
        Simulator?.Sync();
        UpdateTrial();
    }

    private void Refresh()
    {
        (Content as HomeViewModel)?.Update();
        (Content as DetailsViewModel)?.Update();
        (Content as HistoryViewModel)?.Update();
        UpdateTrial();
    }

    private void UpdateTrial()
    {
        var trial = _service.State.Fans.FirstOrDefault(f => f.ConfirmationRemaining is not null);
        // El tiempo venció sin confirmar: los controles vuelven a mostrar el ajuste real.
        if (trial is null && IsTrying) (Content as DetailsViewModel)?.ReloadFans();
        _trialFan = trial?.Fan.Id;
        IsTrying = trial is not null;
        if (trial is null) return;
        TrialTitle = Texts.Format("trial.title", _service.FanName(trial.Fan));
        TrialBody = Texts.Format("trial.body", Math.Ceiling(trial.ConfirmationRemaining!.Value.TotalSeconds));
    }
}
