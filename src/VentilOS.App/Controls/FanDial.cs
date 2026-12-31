using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace VentilOS.App.Controls;

/// <summary>Ventilador de mesa dibujado. Gira en proporción a la velocidad real y se detiene si el real se detiene.</summary>
public sealed class FanDial : Control
{
    public static readonly StyledProperty<double> SpeedProperty = AvaloniaProperty.Register<FanDial, double>(nameof(Speed));
    public static readonly StyledProperty<bool> IsStillProperty = AvaloniaProperty.Register<FanDial, bool>(nameof(IsStill));
    public static readonly StyledProperty<IBrush?> BladeProperty = AvaloniaProperty.Register<FanDial, IBrush?>(nameof(Blade));
    public static readonly StyledProperty<IBrush?> BladeShadeProperty = AvaloniaProperty.Register<FanDial, IBrush?>(nameof(BladeShade));
    public static readonly StyledProperty<IBrush?> WellProperty = AvaloniaProperty.Register<FanDial, IBrush?>(nameof(Well));
    public static readonly StyledProperty<IBrush?> WireProperty = AvaloniaProperty.Register<FanDial, IBrush?>(nameof(Wire));
    public static readonly StyledProperty<IBrush?> RimProperty = AvaloniaProperty.Register<FanDial, IBrush?>(nameof(Rim));

    private const int Blades = 4;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Asleep = TimeSpan.FromSeconds(1);

    private readonly DispatcherTimer _timer = new() { Interval = Frame };
    private (double Size, StreamGeometry Blade, StreamGeometry Edge, StreamGeometry Grille)? _shapes;
    private double _angle;
    private double _pace;

    static FanDial() => AffectsRender<FanDial>(BladeProperty, BladeShadeProperty, WellProperty, WireProperty, RimProperty);

    public FanDial() => _timer.Tick += (_, _) => Turn();

    /// <summary>Velocidad de 0 a 100.</summary>
    public double Speed { get => GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }
    public bool IsStill { get => GetValue(IsStillProperty); set => SetValue(IsStillProperty, value); }
    public IBrush? Blade { get => GetValue(BladeProperty); set => SetValue(BladeProperty, value); }
    public IBrush? BladeShade { get => GetValue(BladeShadeProperty); set => SetValue(BladeShadeProperty, value); }
    public IBrush? Well { get => GetValue(WellProperty); set => SetValue(WellProperty, value); }
    public IBrush? Wire { get => GetValue(WireProperty); set => SetValue(WireProperty, value); }
    public IBrush? Rim { get => GetValue(RimProperty); set => SetValue(RimProperty, value); }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void Turn()
    {
        var hidden = IsStill || !IsEffectivelyVisible
                     || TopLevel.GetTopLevel(this) is Window { WindowState: WindowState.Minimized } or Window { IsVisible: false } or Window { IsActive: false };
        // Solo gira en la ventana que se está usando. Sin nada que mostrar, el temporizador casi se detiene para no gastar procesador.
        _timer.Interval = hidden || (Speed <= 0 && _pace < 0.01) ? Asleep : Frame;
        if (hidden) return;

        // Se acerca poco a poco a la velocidad nueva, como un ventilador con inercia.
        var target = Speed <= 0 ? 0 : 0.2 + Math.Min(Speed, 100) / 100;
        _pace += (target - _pace) * 0.075;
        if (_pace < 0.01) return;
        _angle = (_angle + _pace * 360 * Frame.TotalSeconds) % 360;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size < 20) return;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var radius = size / 2 - 4;

        if (_shapes?.Size != radius) _shapes = (radius, BladeShape(radius * 0.86), BladeEdge(radius * 0.86), GrilleShape(radius));
        var (_, blade, edge, grille) = _shapes.Value;

        context.DrawEllipse(Well, null, center, radius, radius);

        using (context.PushTransform(Matrix.CreateTranslation(center.X, center.Y)))
        {
            for (var i = 0; i < Blades; i++)
            {
                using var _ = context.PushTransform(Matrix.CreateRotation((_angle + i * 360.0 / Blades) * Math.PI / 180));
                context.DrawGeometry(Blade, null, blade);
                context.DrawGeometry(BladeShade, null, edge);
            }

            // Rejilla: aros finos y varillas, siempre quietos por delante de las aspas.
            context.DrawGeometry(null, new Pen(Wire, Math.Max(1, size / 260)), grille);
        }

        context.DrawEllipse(null, new Pen(Rim, size / 40), center, radius - size / 80, radius - size / 80);
        context.DrawEllipse(Rim, null, center, radius * 0.2, radius * 0.2);
        context.DrawEllipse(Well, null, center, radius * 0.13, radius * 0.13);
        context.DrawEllipse(Blade, null, center, radius * 0.07, radius * 0.07);
    }

    private static StreamGeometry GrilleShape(double r)
    {
        var shape = new StreamGeometry();
        using var draw = shape.Open();
        for (var ring = 0.36; ring < 0.95; ring += 0.145)
        {
            var size = new Size(r * ring, r * ring);
            draw.BeginFigure(new Point(-size.Width, 0), false);
            draw.ArcTo(new Point(size.Width, 0), size, 0, false, SweepDirection.Clockwise);
            draw.ArcTo(new Point(-size.Width, 0), size, 0, false, SweepDirection.Clockwise);
            draw.EndFigure(false);
        }

        for (var spoke = 0; spoke < 24; spoke++)
        {
            var (y, x) = Math.SinCos(spoke * Math.PI / 12);
            draw.BeginFigure(new Point(x * r * 0.2, y * r * 0.2), false);
            draw.LineTo(new Point(x * r * 0.97, y * r * 0.97));
            draw.EndFigure(false);
        }

        return shape;
    }

    private static StreamGeometry BladeShape(double r)
    {
        var shape = new StreamGeometry();
        using var draw = shape.Open();
        draw.BeginFigure(new Point(r * 0.10, r * 0.10), true);
        draw.CubicBezierTo(new Point(r * 0.30, r * 0.42), new Point(r * 0.62, r * 0.66), new Point(r * 0.86, r * 0.42));
        draw.CubicBezierTo(new Point(r * 1.04, r * 0.20), new Point(r * 1.02, -r * 0.20), new Point(r * 0.80, -r * 0.30));
        draw.CubicBezierTo(new Point(r * 0.56, -r * 0.36), new Point(r * 0.34, -r * 0.16), new Point(r * 0.10, -r * 0.12));
        draw.EndFigure(true);
        return shape;
    }

    private static StreamGeometry BladeEdge(double r)
    {
        var shape = new StreamGeometry();
        using var draw = shape.Open();
        draw.BeginFigure(new Point(r * 0.10, r * 0.10), true);
        draw.CubicBezierTo(new Point(r * 0.30, r * 0.42), new Point(r * 0.62, r * 0.66), new Point(r * 0.86, r * 0.42));
        draw.CubicBezierTo(new Point(r * 0.64, r * 0.50), new Point(r * 0.36, r * 0.28), new Point(r * 0.10, r * 0.10));
        draw.EndFigure(true);
        return shape;
    }
}
