using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace VentilOS.App.Services;

/// <summary>
/// Colores de la interfaz a partir del color de énfasis del sistema. Se aclara u oscurece
/// lo necesario para que el texto siempre se lea, sea cual sea el color elegido.
/// </summary>
public sealed record Palette(Color Accent, Color Hover, Color OnAccent, Color Blade, Color Shade, Color Rim)
{
    public const double ReadableContrast = 4.5;
    public static readonly Color LightRaised = Color.Parse("#EBEBEB");
    public static readonly Color DarkRaised = Color.Parse("#2A2A2A");

    public static Palette Light(Color system)
    {
        var accent = Adjust(system, LightRaised, -0.01);
        return new(accent, Mix(accent, Colors.Black, 0.18), Colors.White,
            Mix(accent, Colors.White, 0.22), accent, Mix(accent, Colors.Black, 0.25));
    }

    public static Palette Dark(Color system)
    {
        var accent = Adjust(system, DarkRaised, 0.01);
        return new(accent, Mix(accent, Colors.White, 0.18), Color.Parse("#141414"),
            Mix(accent, Colors.Black, 0.18), Mix(accent, Colors.Black, 0.38), Mix(accent, Colors.Black, 0.5));
    }

    /// <summary>Aplica el color a los temas claro y oscuro de la aplicación.</summary>
    public static void Apply(Application app, Color system)
    {
        var (light, dark) = (Light(system), Dark(system));
        light.WriteTo(app, ThemeVariant.Light);
        dark.WriteTo(app, ThemeVariant.Dark);
        foreach (var theme in app.Styles.OfType<FluentTheme>())
        {
            theme.Palettes[ThemeVariant.Light].Accent = light.Accent;
            theme.Palettes[ThemeVariant.Dark].Accent = dark.Accent;
        }
    }

    public static double Contrast(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private void WriteTo(Application app, ThemeVariant variant)
    {
        var resources = (ResourceDictionary)app.Resources.ThemeDictionaries[variant];
        resources["Accent"] = new SolidColorBrush(Accent);
        resources["AccentHover"] = new SolidColorBrush(Hover);
        resources["OnAccent"] = new SolidColorBrush(OnAccent);
        resources["DialBlade"] = new SolidColorBrush(Blade);
        resources["DialShade"] = new SolidColorBrush(Shade);
        resources["DialRim"] = new SolidColorBrush(Rim);
    }

    private static Color Adjust(Color color, Color surface, double step)
    {
        var hsl = new Color(255, color.R, color.G, color.B).ToHsl();
        var lightness = hsl.L;
        var result = hsl.ToRgb();
        while (Contrast(result, surface) < ReadableContrast && lightness is >= 0 and <= 1)
        {
            lightness += step;
            result = new HslColor(1, hsl.H, hsl.S, Math.Clamp(lightness, 0, 1)).ToRgb();
        }

        return result;
    }

    private static Color Mix(Color color, Color other, double amount)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return new Color(255, Channel(color.R, other.R), Channel(color.G, other.G), Channel(color.B, other.B));
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value)
        {
            var c = value / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
