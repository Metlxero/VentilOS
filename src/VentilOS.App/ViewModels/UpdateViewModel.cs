using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core;

namespace VentilOS.App.ViewModels;

/// <summary>Aviso de versión nueva.</summary>
public sealed partial class UpdateViewModel(Updater updater, Action quit) : ObservableObject
{
    private string? _dismissed;

    [ObservableProperty] public partial bool IsVisible { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle))] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string Text { get; set; } = "";
    public bool IsIdle => !IsBusy;
    public static string NotesPage => AppInfo.Repository + "/releases/latest";

    public void Refresh()
    {
        if (IsBusy) return;
        IsVisible = updater.Available is { } found && found.Version != _dismissed;
        if (updater.Available is { } update) Text = Texts.Format("update.available", update.Version);
    }

    [RelayCommand] private void Later() => (_dismissed, IsVisible) = (updater.Available?.Version, false);

    [RelayCommand] private async Task Install()
    {
        (IsBusy, Text) = (true, Texts.Get("update.downloading"));
        var result = await updater.InstallAsync();
        IsBusy = false;
        if (result == SetupResult.Done) quit();
        else Text = Texts.Get(result == SetupResult.Declined ? "home.activate.declined" : "update.failed");
    }
}
