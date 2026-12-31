using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.App.Views;
using VentilOS.Core;
using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Ipc;

namespace VentilOS.App;

public sealed class App : Application
{
    public static bool UseSimulator { get; set; } = true;
    public static bool StartInTray { get; set; }

    /// <summary>Dónde se guardan los ajustes. Las pruebas usan otra ruta para no tocar los del usuario.</summary>
    public static string ConfigPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name, "config.json");

    private static readonly string[] QuickProfiles =
        [ControlService.AutomaticId, BuiltInProfiles.SilentId, BuiltInProfiles.BalancedId, BuiltInProfiles.GamingId, BuiltInProfiles.MaximumId];

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private ControlService _service = null!;
    private MainWindow _window = null!;
    private Companion _companion = null!;
    private OverlayWindow? _overlay;
    private IDisposable? _hotkeys;
    // macOS no admite sustituir el menú de la bandeja: se conserva el mismo y se cambia su contenido.
    private readonly NativeMenu _menu = new();
    private TrayIcon? _tray;
    private string? _trayText;
    private Color _trayColor;
    private bool _quitting;
    private Updater? _updater;
    private UpdateViewModel? _update;
    // La primera consulta espera a que el servicio diga qué catálogo tiene.
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(20) };

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Name = AppInfo.Name;
            _service = UseSimulator || !OperatingSystem.IsWindows()
                ? new ControlService(ConfigPath)
                : new ControlService(ConfigPath, new FeedClient(), new WindowsSetup());
            Texts.Use(_service.Config.Language);
            UseTheme(_service.Config.Theme);
            if (PlatformSettings is { } platform)
            {
                UseAccent(platform.GetColorValues().AccentColor1);
                platform.ColorValuesChanged += (_, colors) => UseAccent(colors.AccentColor1);
            }

            _companion = new Companion(_service, Path.GetDirectoryName(ConfigPath)!, onScreen: action => Dispatcher.UIThread.Post(action));
            _companion.Hot += t => new NoticeWindow(Texts.Get("notice.hot.title"), Texts.Format("notice.hot.body", Wording.Temperature(t))).Show();
            _service.Updated += UpdateExtras;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _window = new MainWindow();
            ShowShell(Section.Home);
            _window.Closing += (_, e) =>
            {
                if (_quitting) return;
                if (_service.Config.KeepInTray && e.CloseReason == WindowCloseReason.WindowClosing)
                {
                    e.Cancel = true;
                    _window.Hide();
                    return;
                }

                Quit(desktop);
            };
            // Pase lo que pase al salir, los ventiladores vuelven a automático.
            desktop.Exit += (_, _) =>
            {
                _hotkeys?.Dispose();
                _companion.Dispose();
                _service.Dispose();
            };
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
                activatable.Activated += (_, e) =>
                {
                    if (e.Kind == ActivationKind.Reopen) OpenWindow();
                };

            CreateTray(desktop);
            _service.Updated += UpdateTray;
            _service.Restructured += () => CreateTray(desktop);
            if (!StartInTray) desktop.MainWindow = _window;
            Program.OpenRequested += () => Dispatcher.UIThread.Post(OpenWindow);
            Program.QuitRequested += () => Dispatcher.UIThread.Post(() => Quit(desktop));
            if (!UseSimulator)
            {
                _updater = Updater.Create(Path.Combine(Path.GetTempPath(), AppInfo.Name));
                _update = new UpdateViewModel(_updater, () => Quit(desktop));
                if (_window.DataContext is ShellViewModel shell) shell.Update = _update;
                _updateTimer.Tick += async (_, _) => await LookForUpdates();
                _updateTimer.Start();
            }

            var timer = new DispatcherTimer { Interval = Second };
            timer.Tick += (_, _) => _service.Advance(Second);
            timer.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowShell(Section page)
    {
        (_window.DataContext as ShellViewModel)?.Dispose();
        _window.DataContext = null;
        _window.Content = new ShellView();
        _window.DataContext = new ShellViewModel(_service, ChangeLanguage, UseTheme, _companion, page) { Update = _update };
    }

    private async Task LookForUpdates()
    {
        _updateTimer.Interval = TimeSpan.FromHours(24);
        if (_updater is null || !_service.Config.CheckUpdates || !await _updater.CheckAsync(_service.Report?.CatalogVersion)) return;
        if (_updater.Catalog is { } catalog) _service.UseCatalog(catalog.Text, catalog.Signature);
        _update?.Refresh();
    }

    private void ChangeLanguage(string language)
    {
        Texts.Use(language);
        // Se espera a que termine el evento de la lista antes de rehacer la pantalla que la contiene.
        Dispatcher.UIThread.Post(() =>
        {
            ShowShell(Section.Settings);
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) CreateTray(desktop);
        });
    }

    private void UseTheme(ThemePreference theme) => RequestedThemeVariant = theme switch
    {
        ThemePreference.Light => ThemeVariant.Light,
        ThemePreference.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default,
    };

    private void UseAccent(Color system)
    {
        Palette.Apply(this, system);
        _trayColor = Palette.Light(system).Accent;
        _trayText = null;
        UpdateTray();
    }

    /// <summary>La ventana flotante y los atajos siguen lo que diga Ajustes.</summary>
    private void UpdateExtras()
    {
        if (_quitting) return;
        if (_service.Config.ShowOverlay && _overlay is null) (_overlay = new OverlayWindow()).Show();
        if (!_service.Config.ShowOverlay && _overlay is not null)
        {
            _overlay.Close();
            _overlay = null;
        }

        if (_overlay is not null)
        {
            var fan = _service.State.Fans.FirstOrDefault();
            _overlay.Text = Wording.Temperature(Companion.Processor(_service.State)) + (fan is null ? "" : "   " + HomeViewModel.Reading(fan));
        }

        if (!OperatingSystem.IsWindows() || _service.Config.UseHotkeys == _hotkeys is not null) return;
        _hotkeys?.Dispose();
        _hotkeys = _service.Config.UseHotkeys
            ? new Hotkeys(QuickProfiles.Length, i => Dispatcher.UIThread.Post(() =>
            {
                if (_service is { CanControl: true, HasPermission: true }) _service.Apply(QuickProfiles[i]);
            })) : null;
    }

    private void OpenWindow()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    private void Quit(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _quitting = true;
        _overlay?.Close();
        _tray?.Dispose();
        desktop.Shutdown();
    }

    private void CreateTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _menu.Items.Clear();
        NativeMenuItem Add(string text, Action action)
        {
            var item = new NativeMenuItem(text);
            item.Click += (_, _) => action();
            _menu.Items.Add(item);
            return item;
        }

        Add(Texts.Get("tray.open"), OpenWindow);
        _menu.Items.Add(new NativeMenuItemSeparator());
        if (_service is { CanControl: true, HasPermission: true })
        {
            foreach (var id in QuickProfiles) Add(Texts.Get("key." + id), () => _service.Apply(id)).ToggleType = MenuItemToggleType.Radio;
            foreach (var profile in _service.CustomProfiles)
                Add(profile.Name, () => _service.Apply(profile.Id)).ToggleType = MenuItemToggleType.Radio;
            _menu.Items.Add(new NativeMenuItemSeparator());
        }

        Add(Texts.Get("tray.quit"), () => Quit(desktop));

        if (_tray is null)
        {
            _tray = new TrayIcon { Menu = _menu };
            _tray.Clicked += (_, _) => OpenWindow();
            TrayIcon.SetIcons(this, [_tray]);
        }

        UpdateTray();
    }

    private void UpdateTray()
    {
        if (_tray is null) return;
        var processor = _service.State.Sensors.FirstOrDefault(s =>
            s.Sensor is { Component: ComponentKind.Cpu, Kind: SensorKind.Temperature, IsPrimary: true })?.Value;
        var text = processor is { } t ? Math.Round(t).ToString("0") : "–";
        var active = _service.Config.ActiveProfileId;
        var name = _service.ProfileName(active);

        _tray.ToolTipText = $"{AppInfo.Name}: {Wording.Temperature(processor)}, {name}";
        foreach (var item in _menu.Items.OfType<NativeMenuItem>().Where(i => i.ToggleType == MenuItemToggleType.Radio))
            item.IsChecked = item.Header == name;
        if (text == _trayText) return;
        _trayText = text;
        _tray.Icon = DrawTrayIcon(text, _trayColor);
    }

    /// <summary>La temperatura escrita en el icono, legible sobre barras claras y oscuras.</summary>
    private static WindowIcon DrawTrayIcon(string text, Color color)
    {
        var bitmap = new RenderTargetBitmap(new PixelSize(64, 64));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, 64, 64), 14, 14);
            var formatted = new FormattedText(text, Texts.Culture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("avares://VentilOS.App/Assets/Fonts#Figtree"), weight: FontWeight.SemiBold),
                text.Length > 2 ? 30 : 42, Brushes.White);
            context.DrawText(formatted, new Point((64 - formatted.Width) / 2, (64 - formatted.Height) / 2));
        }

        return new WindowIcon(bitmap);
    }
}
