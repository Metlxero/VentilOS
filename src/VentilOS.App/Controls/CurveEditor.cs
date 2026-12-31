using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using VentilOS.App.Services;
using VentilOS.Core.Control;

namespace VentilOS.App.Controls;

/// <summary>Editor de curvas con ratón y teclado. Siempre produce una curva válida.</summary>
public sealed class CurveEditor : Control
{
    public static readonly StyledProperty<IReadOnlyList<CurvePoint>> PointsProperty =
        AvaloniaProperty.Register<CurveEditor, IReadOnlyList<CurvePoint>>(nameof(Points), [],
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);
    public static readonly StyledProperty<double?> TemperatureProperty = AvaloniaProperty.Register<CurveEditor, double?>(nameof(Temperature));
    public static readonly StyledProperty<double> FloorProperty = AvaloniaProperty.Register<CurveEditor, double>(nameof(Floor));
    public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<CurveEditor, IBrush?>(nameof(Line));
    public static readonly StyledProperty<IBrush?> GridProperty = AvaloniaProperty.Register<CurveEditor, IBrush?>(nameof(Grid));
    public static readonly StyledProperty<IBrush?> LabelProperty = AvaloniaProperty.Register<CurveEditor, IBrush?>(nameof(Label));
    public static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<CurveEditor, IBrush?>(nameof(Surface));

    private const double Coldest = 20, Hottest = 100, Gap = 1;
    private const double Left = 40, Right = 12, Top = 12, Bottom = 28;
    private const double Reach = 16;

    private int _selected;
    private bool _dragging;

    static CurveEditor()
    {
        AffectsRender<CurveEditor>(PointsProperty, TemperatureProperty, FloorProperty, LineProperty, GridProperty, LabelProperty, SurfaceProperty, IsFocusedProperty);
        FocusableProperty.OverrideDefaultValue<CurveEditor>(true);
    }

    public IReadOnlyList<CurvePoint> Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public double? Temperature { get => GetValue(TemperatureProperty); set => SetValue(TemperatureProperty, value); }
    public double Floor { get => GetValue(FloorProperty); set => SetValue(FloorProperty, value); }
    public IBrush? Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public IBrush? Grid { get => GetValue(GridProperty); set => SetValue(GridProperty, value); }
    public IBrush? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public IBrush? Surface { get => GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != PointsProperty) return;
        _selected = Math.Clamp(_selected, 0, Math.Max(0, Points.Count - 1));
        Announce();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsEffectivelyEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        var position = e.GetPosition(this);
        var hit = HitTest(position);
        if (hit < 0 && e.ClickCount == 2) hit = Insert(position);
        if (hit < 0) return;
        _selected = hit;
        _dragging = true;
        e.Pointer.Capture(this);
        e.Handled = true;
        Announce();
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        Cursor = new Cursor(_dragging || HitTest(position) >= 0 ? StandardCursorType.Hand : StandardCursorType.Arrow);
        if (!_dragging) return;
        var value = ToValue(position);
        Move(value.Temperature, value.Percent);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = false;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Points.Count == 0) return;
        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && e.Key != Key.Tab ? 5 : 1;
        var point = Points[_selected];
        switch (e.Key)
        {
            case Key.Left: Move(point.Temperature - step, point.Percent); break;
            case Key.Right: Move(point.Temperature + step, point.Percent); break;
            case Key.Up: Move(point.Temperature, point.Percent + step); break;
            case Key.Down: Move(point.Temperature, point.Percent - step); break;
            case Key.Delete or Key.Back when Points.Count > 2:
                Points = [.. Points.Where((_, i) => i != _selected)];
                break;
            // En el primer y último punto, Tab sale del editor para no atrapar el teclado.
            case Key.Tab when !e.KeyModifiers.HasFlag(KeyModifiers.Shift) && _selected < Points.Count - 1: _selected++; break;
            case Key.Tab when e.KeyModifiers.HasFlag(KeyModifiers.Shift) && _selected > 0: _selected--; break;
            default: return;
        }

        e.Handled = true;
        Announce();
        InvalidateVisual();
    }

    private void Move(double temperature, double percent)
    {
        var points = Points.ToArray();
        var low = _selected == 0 ? Coldest : points[_selected - 1].Temperature + Gap;
        var high = _selected == points.Length - 1 ? Hottest : points[_selected + 1].Temperature - Gap;
        var slowest = _selected == 0 ? 0 : points[_selected - 1].Percent;
        var fastest = _selected == points.Length - 1 ? 100 : points[_selected + 1].Percent;
        if (low > high || slowest > fastest) return;
        points[_selected] = new CurvePoint(
            Math.Clamp(Math.Round(temperature), low, high), Math.Clamp(Math.Round(percent), slowest, fastest));
        Points = points;
    }

    private int Insert(Point position)
    {
        if (Points.Count is < 2 or >= FanCurve.MaximumPoints) return -1;
        var temperature = Math.Round(ToValue(position).Temperature);
        if (temperature is < Coldest or > Hottest || Points.Any(p => Math.Abs(p.Temperature - temperature) < Gap)) return -1;
        // Nace sobre la línea: agregar un punto no cambia la curva hasta moverlo.
        var added = new CurvePoint(temperature, Math.Round(new FanCurve(Points).Evaluate(temperature)));
        CurvePoint[] points = [.. Points.Append(added).OrderBy(p => p.Temperature)];
        Points = points;
        return Array.IndexOf(points, added);
    }

    private int HitTest(Point position)
    {
        var best = -1;
        var distance = Reach;
        for (var i = 0; i < Points.Count; i++)
        {
            var d = Point.Distance(position, ToScreen(Points[i].Temperature, Points[i].Percent));
            if (d < distance) (best, distance) = (i, d);
        }

        return best;
    }

    private Point ToScreen(double temperature, double percent) => new(
        Left + (Math.Clamp(temperature, Coldest, Hottest) - Coldest) / (Hottest - Coldest) * (Bounds.Width - Left - Right),
        Top + (100 - percent) / 100 * (Bounds.Height - Top - Bottom));

    private CurvePoint ToValue(Point p) => new(
        Coldest + (p.X - Left) / (Bounds.Width - Left - Right) * (Hottest - Coldest),
        100 - (p.Y - Top) / (Bounds.Height - Top - Bottom) * 100);

    private void Announce()
    {
        if (Points.Count == 0) return;
        var point = Points[_selected];
        AutomationProperties.SetHelpText(this, Texts.Format("details.curve.point", point.Temperature, point.Percent));
    }

    public override void Render(DrawingContext context)
    {
        // Fondo transparente para recibir el ratón en toda la superficie.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Bounds.Width < 120 || Bounds.Height < 90) return;
        var hairline = new Pen(Grid, 1);
        for (var percent = 0; percent <= 100; percent += 25)
        {
            var y = ToScreen(Coldest, percent).Y;
            context.DrawLine(hairline, new Point(Left, y), new Point(Bounds.Width - Right, y));
            Write(context, $"{percent} %", new Point(Left - 8, y), Align.Right);
        }

        for (var temperature = 20; temperature <= 100; temperature += 20)
        {
            var x = ToScreen(temperature, 0).X;
            Write(context, $"{temperature} °C", new Point(x, Bounds.Height - 10),
                temperature == 100 ? Align.Right : Align.Center);
        }

        if (Points.Count == 0) return;

        if (Temperature is { } now)
        {
            var x = ToScreen(now, 0).X;
            context.DrawLine(new Pen(Label, 1, new DashStyle([3, 3], 0)), new Point(x, Top), new Point(x, Bounds.Height - Bottom));
        }

        var line = new Pen(Line, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var previous = ToScreen(Coldest, Math.Max(Floor, Points[0].Percent));
        // La línea muestra lo que hará el ventilador: nunca baja del mínimo seguro.
        for (var t = Coldest + 1; t <= Hottest; t++)
        {
            var next = ToScreen(t, Math.Max(Floor, Interpolate(t)));
            context.DrawLine(line, previous, next);
            previous = next;
        }

        for (var i = 0; i < Points.Count; i++)
        {
            var center = ToScreen(Points[i].Temperature, Points[i].Percent);
            var chosen = i == _selected && IsFocused;
            context.DrawEllipse(chosen ? Line : Surface, new Pen(Line, 2), center, chosen ? 8 : 6, chosen ? 8 : 6);
            if (!chosen) continue;
            var above = center.Y > Top + 28;
            Write(context, Texts.Format("details.curve.point", Points[i].Temperature, Points[i].Percent),
                new Point(Math.Clamp(center.X, Left + 40, Bounds.Width - Right - 40), center.Y + (above ? -20 : 20)), Align.Center);
        }
    }

    private double Interpolate(double temperature)
    {
        if (temperature <= Points[0].Temperature) return Points[0].Percent;
        for (var i = 1; i < Points.Count; i++)
        {
            var (low, high) = (Points[i - 1], Points[i]);
            if (temperature <= high.Temperature)
                return low.Percent + (temperature - low.Temperature) / (high.Temperature - low.Temperature) * (high.Percent - low.Percent);
        }

        return Points[^1].Percent;
    }

    private void Write(DrawingContext context, string text, Point anchor, Align align)
    {
        var formatted = new FormattedText(text, Texts.Culture, FlowDirection.LeftToRight,
            new Typeface(TextElementFont), 12, Label);
        var x = align switch
        {
            Align.Right => anchor.X - formatted.Width,
            Align.Center => anchor.X - formatted.Width / 2,
            _ => anchor.X,
        };
        context.DrawText(formatted, new Point(x, anchor.Y - formatted.Height / 2));
    }

    private FontFamily TextElementFont => GetValue(Avalonia.Controls.Documents.TextElement.FontFamilyProperty);

    private enum Align { Right, Center }
}
