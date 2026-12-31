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

    public SettingsViewModel(ControlService service, Action<string> changeLanguage, Action<ThemePreference> changeTheme)
    {
        _service = service;
        var config = service.Config;
        Theme = Themes.First(t => t.Value == config.Theme);
        Language = Languages.First(l => l.Value == (Texts.IsEnglish ? "en" : "es"));
        ReduceMotion = config.ReduceMotion;
        KeepInTray = config.KeepInTray;
        Critical = (decimal)new SafetyOptions { CriticalTemperature = config.CriticalTemperature }.CriticalTemperature;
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

    public string MachineName => Wording.MachineName(_service.Machine.Identity);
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
    partial void OnKeepInTrayChanged(bool value) => Save(c => c with { KeepInTray = value });

    partial void OnCriticalChanged(decimal? value)
    {
        if (_changeTheme is null || value is not { } degrees) return;
        _service.SetCritical((double)degrees);
        Message = _service.SaveFailed ? Texts.Get("settings.savefailed") : null;
    }

    [RelayCommand] private void Grant() => _service.CompleteSetup(allow: true);
    [RelayCommand] private void Revoke() => _service.Revoke();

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
