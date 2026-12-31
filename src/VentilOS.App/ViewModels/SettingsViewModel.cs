using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core.Configuration;
using VentilOS.Core.Safety;

namespace VentilOS.App.ViewModels;

public sealed record Choice<TValue>(TValue Value, string Name);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ControlService _service;
    private readonly Action<string>? _changeLanguage;
    private readonly Action<ThemePreference>? _changeTheme;

    public SettingsViewModel(ControlService service, Companion companion, Action<string> changeLanguage, Action<ThemePreference> changeTheme)
    {
        _service = service;
        Automation = new AutomationViewModel(service, companion);
        var config = service.Config;
        Theme = Themes.First(t => t.Value == config.Theme);
        Language = Languages.First(l => l.Value == (Texts.IsEnglish ? "en" : "es"));
        ReduceMotion = config.ReduceMotion;
        KeepInTray = config.KeepInTray;
        CheckUpdates = config.CheckUpdates;
        ShowOverlay = config.ShowOverlay;
        UseHotkeys = config.UseHotkeys;
        UseAlert = config.AlertTemperature is not null;
        Alert = (decimal)(config.AlertTemperature ?? UsualAlert);
        Critical = (decimal)new SafetyOptions { CriticalTemperature = config.CriticalTemperature }.CriticalTemperature;
        IsWindows = service.Setup is not null;
        StartsWithWindows = service.Setup?.StartsWithWindows ?? false;
        // Se asignan al final para que cargar los valores no cuente como un cambio del usuario.
        _changeLanguage = changeLanguage;
        _changeTheme = changeTheme;
        Message = service.LoadOutcome switch
        {
            ConfigLoadOutcome.RecoveredFromBackup => Texts.Get("settings.recovered"),
            ConfigLoadOutcome.ResetToDefaults => Texts.Get("settings.reset"),
            _ => null,
        };
    }

    public IReadOnlyList<Choice<ThemePreference>> Themes { get; } =
    [
        new(ThemePreference.System, Texts.Get("theme.system")),
        new(ThemePreference.Light, Texts.Get("theme.light")),
        new(ThemePreference.Dark, Texts.Get("theme.dark")),
    ];

    public IReadOnlyList<Choice<string>> Languages { get; } = [new("es", "Español"), new("en", "English")];

    public string MachineName => Wording.MachineName(_service.Machine);
    public string SupportText => Wording.Support(_service.Support.Reason);
    public bool CanControl => _service.CanControl;
    public bool HasPermission => _service.HasPermission;
    public bool CanGrant => CanControl && !HasPermission;
    public bool CanRevoke => CanControl && HasPermission;
    public decimal LowestCritical => (decimal)SafetyOptions.LowestCritical;
    public decimal HighestCritical => (decimal)SafetyOptions.HighestCritical;

    [ObservableProperty] public partial Choice<ThemePreference> Theme { get; set; }
    [ObservableProperty] public partial Choice<string> Language { get; set; }
    [ObservableProperty] public partial bool ReduceMotion { get; set; }
    [ObservableProperty] public partial bool KeepInTray { get; set; }
    private const double UsualAlert = 85;
    public AutomationViewModel Automation { get; }
    public static string IssuePage => Core.AppInfo.Repository + "/issues/new?template=compatibilidad.yml";
    [ObservableProperty] public partial bool ShowOverlay { get; set; }
    [ObservableProperty] public partial bool UseHotkeys { get; set; }
    [ObservableProperty] public partial bool UseAlert { get; set; }
    [ObservableProperty] public partial decimal? Alert { get; set; }
    [ObservableProperty] public partial bool CheckUpdates { get; set; }
    public string VersionText => Texts.Format("settings.version", Updater.CurrentVersion);
    /// <summary>Opciones que solo existen con el programa real en Windows.</summary>
    public bool IsWindows { get; }
    public bool HasReport => _service.Report is not null;
    [ObservableProperty] public partial bool StartsWithWindows { get; set; }
    [ObservableProperty] public partial decimal? Critical { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }

    partial void OnThemeChanged(Choice<ThemePreference> value)
    {
        if (_changeTheme is null) return;
        Save(c => c with { Theme = value.Value });
        _changeTheme(value.Value);
    }

    partial void OnLanguageChanged(Choice<string> value)
    {
        if (_changeLanguage is null) return;
        Save(c => c with { Language = value.Value });
        _changeLanguage(value.Value);
    }

    partial void OnReduceMotionChanged(bool value) => Save(c => c with { ReduceMotion = value });
    partial void OnCheckUpdatesChanged(bool value) => Save(c => c with { CheckUpdates = value });
    partial void OnShowOverlayChanged(bool value) => Save(c => c with { ShowOverlay = value });
    partial void OnUseHotkeysChanged(bool value) => Save(c => c with { UseHotkeys = value });
    partial void OnUseAlertChanged(bool value) => Save(c => c with { AlertTemperature = value ? (double)(Alert ?? (decimal)UsualAlert) : null });
    partial void OnAlertChanged(decimal? value)
    {
        if (UseAlert && value is { } degrees) Save(c => c with { AlertTemperature = (double)degrees });
    }

    partial void OnKeepInTrayChanged(bool value) => Save(c => c with { KeepInTray = value });

    partial void OnStartsWithWindowsChanged(bool value)
    {
        if (_changeTheme is null || _service.Setup is null) return;
        try
        {
            _service.Setup.StartsWithWindows = value;
            Message = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Message = Texts.Get("settings.startfailed");
        }
    }

    partial void OnCriticalChanged(decimal? value)
    {
        if (_changeTheme is null || value is not { } degrees) return;
        _service.SetCritical((double)degrees);
        Message = _service.SaveFailed ? Texts.Get("settings.savefailed") : null;
    }

    [RelayCommand] private void Grant() => _service.AskToControl();
    [RelayCommand] private void Revoke() => _service.Revoke();

    [RelayCommand] private async Task RemoveReader()
    {
        if (_service.Setup is null) return;
        Message = await _service.Setup.RemoveAsync() switch
        {
            SetupResult.Done => Texts.Get("settings.reader.removed"),
            SetupResult.Declined => Texts.Get("home.activate.declined"),
            _ => Texts.Get("settings.reader.failed"),
        };
    }

    public string? CreateReport() => _service.Report is { } report ? ReportText.Create(report, _service.State) : null;

    public AppConfig Current => _service.Config;

    /// <summary>Restaura una copia. Si no es válida, no cambia nada.</summary>
    public void Import(string text)
    {
        try
        {
            _service.Import(text);
        }
        catch (InvalidDataException)
        {
            Message = Texts.Get("settings.importfailed");
            return;
        }

        _changeTheme?.Invoke(_service.Config.Theme);
        _changeLanguage?.Invoke(_service.Config.Language ?? Language.Value);
    }

    private void Save(Func<AppConfig, AppConfig> change)
    {
        if (_changeTheme is null) return;
        _service.Save(change(_service.Config));
        Message = _service.SaveFailed ? Texts.Get("settings.savefailed") : null;
    }
}
