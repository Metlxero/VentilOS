using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using VentilOS.App.Services;
using VentilOS.Core;

namespace VentilOS.App.Views;

/// <summary>Ventana pequeña en una esquina, que no aparece en la barra de tareas ni quita el foco.</summary>
public abstract class FloatingWindow : Window
{
    private const int Margin0 = 16;
    private readonly bool _atTop;

    protected FloatingWindow(bool atTop)
    {
        _atTop = atTop;
        Title = AppInfo.Name;
        WindowDecorations = WindowDecorations.None;
        SizeToContent = SizeToContent.WidthAndHeight;
        (ShowInTaskbar, ShowActivated, Topmost, CanResize) = (false, false, true, false);
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        SizeChanged += (_, _) => Place();
        Opened += (_, _) => Place();
    }

    private void Place()
    {
        if (Screens.Primary is not { } screen) return;
        var size = PixelSize.FromSize(ClientSize, screen.Scaling);
        var area = screen.WorkingArea;
        Position = new PixelPoint(area.Right - size.Width - Margin0, _atTop ? area.Y + Margin0 : area.Bottom - size.Height - Margin0);
    }

    protected static IBrush? Brush(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) ? value as IBrush : null;
}

/// <summary>Temperatura y RPM sobre los demás programas. Los clics la atraviesan.</summary>
public sealed class OverlayWindow : FloatingWindow
{
    private readonly TextBlock _text = new() { FontSize = 15, FontWeight = FontWeight.Medium, Foreground = Brushes.White, Classes = { "number" } };

    public OverlayWindow() : base(atTop: true)
    {
        IsHitTestVisible = false;
        // Fondo oscuro fijo: se ve igual sobre un juego que sobre una página blanca.
        Content = new Border { Background = new SolidColorBrush(Color.Parse("#CC141414")), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 6), Child = _text };
        Opened += (_, _) =>
        {
            const int extendedStyle = -20, layered = 0x80000, transparent = 0x20, noActivate = 0x8000000;
            if (OperatingSystem.IsWindows() && TryGetPlatformHandle() is { } handle)
                SetWindowLongPtr(handle.Handle, extendedStyle, GetWindowLongPtr(handle.Handle, extendedStyle) | layered | transparent | noActivate);
        };
    }

    public string Text { get => _text.Text ?? ""; set => _text.Text = value; }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
}

/// <summary>Aviso que se cierra solo o con un clic.</summary>
public sealed class NoticeWindow : FloatingWindow
{
    private static readonly TimeSpan Shown = TimeSpan.FromSeconds(15);

    public NoticeWindow(string title, string body) : base(atTop: false)
    {
        var close = new Button { Content = Texts.Get("refusal.close"), Margin = new Thickness(0, 8, 0, 0) };
        close.Click += (_, _) => Close();
        var panel = new StackPanel
        {
            Spacing = 4, Width = 320,
            Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap }, close },
        };
        AutomationProperties.SetLiveSetting(panel, AutomationLiveSetting.Assertive);
        Content = new Border { Background = Brush("Card"), BorderBrush = Brush("ButtonEdge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 16), Child = panel };
        DispatcherTimer.RunOnce(Close, Shown);
    }
}
