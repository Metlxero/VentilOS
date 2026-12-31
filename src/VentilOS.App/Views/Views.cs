using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.Core;
using VentilOS.Core.Configuration;

namespace VentilOS.App.Views;

public sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = AppInfo.Name;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://VentilOS.App/Assets/VentilOS.ico")));
        (Width, Height, MinWidth, MinHeight) = (960, 720, 720, 560);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }
}

internal static class Links
{
    public static async void Open(Visual from, string address)
    {
        if (TopLevel.GetTopLevel(from) is { } top) await top.Launcher.LaunchUriAsync(new Uri(address));
    }
}

public sealed partial class ShellView : UserControl
{
    public ShellView() => AvaloniaXamlLoader.Load(this);

    private void OpenNotes(object? sender, RoutedEventArgs e) => Links.Open(this, UpdateViewModel.NotesPage);
}

public sealed partial class WelcomeView : UserControl { public WelcomeView() => AvaloniaXamlLoader.Load(this); }

public sealed partial class ReviewView : UserControl { public ReviewView() => AvaloniaXamlLoader.Load(this); }

public sealed partial class HomeView : UserControl
{
    public HomeView() => AvaloniaXamlLoader.Load(this);

    private void OpenDriverPage(object? sender, RoutedEventArgs e) => Links.Open(this, HomeViewModel.DriverPage);
    private void OpenPowerSettings(object? sender, RoutedEventArgs e) => Links.Open(this, HomeViewModel.PowerSettings);
}

public sealed partial class DetailsView : UserControl { public DetailsView() => AvaloniaXamlLoader.Load(this); }

public sealed partial class HistoryView : UserControl
{
    public HistoryView() => AvaloniaXamlLoader.Load(this);

    private async void SaveCsv(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not HistoryViewModel model || TopLevel.GetTopLevel(this) is not { } top) return;
        try
        {
            using var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = $"historial-{AppInfo.Name}.csv", DefaultExtension = "csv",
            });
            if (file is null) return;
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            // Con esta marca, Excel reconoce los acentos.
            await stream.WriteAsync(new byte[] { 0xEF, 0xBB, 0xBF });
            await stream.WriteAsync(Encoding.UTF8.GetBytes(model.Csv()));
            model.Message = Texts.Get("history.saved");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            model.Message = Texts.Get("settings.filefailed");
        }
    }
}

public sealed partial class SettingsView : UserControl
{
    private static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };

    public SettingsView() => AvaloniaXamlLoader.Load(this);

    private async void Export(object? sender, RoutedEventArgs e) => await WithFiles(async (storage, model) =>
    {
        using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = AppInfo.Name + ".json", DefaultExtension = "json", FileTypeChoices = [Json],
        });
        if (file is null) return;
        await using var stream = await file.OpenWriteAsync();
        stream.SetLength(0);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(ConfigStore.Export(model.Current)));
        model.Message = Texts.Get("settings.exported");
    });

    private async void SaveReport(object? sender, RoutedEventArgs e) => await WithFiles(async (storage, model) =>
    {
        if (model.CreateReport() is not { } text) return;
        using var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = $"informe-{AppInfo.Name}.txt", DefaultExtension = "txt",
        });
        if (file is null) return;
        await using var stream = await file.OpenWriteAsync();
        stream.SetLength(0);
        await stream.WriteAsync(Encoding.UTF8.GetBytes(text));
        model.Message = Texts.Get("settings.reportsaved");
    });

    /// <summary>No envía nada: copia el informe y abre GitHub, donde la persona lo pega y decide.</summary>
    private async void ShareReport(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel model || model.CreateReport() is not { } text || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(text);
        model.Message = Texts.Get("settings.share.copied");
        Links.Open(this, SettingsViewModel.IssuePage);
    }

    private void LookForPrograms(object? sender, Avalonia.Input.FocusChangedEventArgs e) => (DataContext as SettingsViewModel)?.Automation.LookForPrograms();

    private async void Import(object? sender, RoutedEventArgs e) => await WithFiles(async (storage, model) =>
    {
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [Json] });
        if (files.Count == 0) return;
        using var file = files[0];
        using var reader = new StreamReader(await file.OpenReadAsync());
        model.Import(await reader.ReadToEndAsync());
    });

    private async Task WithFiles(Func<IStorageProvider, SettingsViewModel, Task> action)
    {
        if (DataContext is not SettingsViewModel model || TopLevel.GetTopLevel(this) is not { } top) return;
        try
        {
            await action(top.StorageProvider, model);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            model.Message = Texts.Get("settings.filefailed");
        }
    }
}
