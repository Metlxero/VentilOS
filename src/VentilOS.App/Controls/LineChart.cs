using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using VentilOS.App.Services;

namespace VentilOS.App.Controls;

/// <param name="Points">Ordenados por X. Un valor vacío deja un hueco en la línea.</param>
/// <param name="IsMain">Lleva el color de énfasis. Las demás son la referencia, en gris.</param>
public sealed record ChartLine(string Name, IReadOnlyList<(double X, double? Y)> Points, bool IsMain = true);

/// <param name="Label">Texto de un punto del eje horizontal.</param>
public sealed record ChartData(IReadOnlyList<ChartLine> Lines, string Unit, double From, double To, Func<double, string> Label);

/// <summary>Gráfica de líneas con un solo eje. Al pasar el ratón o usar las flechas muestra el valor exacto.</summary>
public sealed class LineChart : Control
{
    public static readonly StyledProperty<ChartData?> DataProperty = AvaloniaProperty.Register<LineChart, ChartData?>(nameof(Data));
    public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<LineChart, IBrush?>(nameof(Line));
    public static readonly StyledProperty<IBrush?> GridProperty = AvaloniaProperty.Register<LineChart, IBrush?>(nameof(Grid));
    public static readonly StyledProperty<IBrush?> LabelProperty = AvaloniaProperty.Register<LineChart, IBrush?>(nameof(Label));
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<LineChart, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> SurfaceProperty = AvaloniaProperty.Register<LineChart, IBrush?>(nameof(Surface));

    private const double Left = 48, Right = 16, Top = 12, Bottom = 28, NameWidth = 64;
    private double? _cursor;

    static LineChart()
    {
        AffectsRender<LineChart>(DataProperty, LineProperty, GridProperty, LabelProperty, InkProperty, SurfaceProperty, IsFocusedProperty);
        FocusableProperty.OverrideDefaultValue<LineChart>(true);
    }

    public ChartData? Data { get => GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public IBrush? Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }
    public IBrush? Grid { get => GetValue(GridProperty); set => SetValue(GridProperty, value); }
    public IBrush? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public IBrush? Surface { get => GetValue(SurfaceProperty); set => SetValue(SurfaceProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer(this);

    private double PlotRight => Bounds.Width - Right - (Data is { Lines.Count: > 1 } ? NameWidth : 0);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Data is not { } data) return;
        MoveTo(data.From + (e.GetPosition(this).X - Left) / (PlotRight - Left) * (data.To - data.From));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _cursor = null;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Data is not { } data || e.Key is not (Key.Left or Key.Right)) return;
        MoveTo((_cursor ?? data.To) + (e.Key == Key.Left ? -1 : 1) * (data.To - data.From) / 60);
        e.Handled = true;
    }

    private void MoveTo(double x)
    {
        if (Data is not { } data) return;
        _cursor = Math.Clamp(x, data.From, data.To);
        var values = Values(data, _cursor.Value);
        // El lector de pantalla dice lo mismo que muestra la etiqueta.
        Avalonia.Automation.AutomationProperties.SetHelpText(this, string.Join(", ", values.Select(v => v.Text).Prepend(data.Label(_cursor.Value))));
        InvalidateVisual();
    }

    private static List<(ChartLine Line, double X, double Y, string Text)> Values(ChartData data, double x)
    {
        var near = (data.To - data.From) / 30;
        return [.. from line in data.Lines
            let point = line.Points.Where(p => p.Y is not null).OrderBy(p => Math.Abs(p.X - x)).Cast<(double X, double? Y)?>().FirstOrDefault()
            where point is { } p && Math.Abs(p.X - x) <= near
            let y = point.Value.Y!.Value
            select (line, point.Value.X, y, (data.Lines.Count > 1 ? line.Name + ": " : "") + Wording.Number(y) + " " + data.Unit)];
    }

    public override void Render(DrawingContext context)
    {
        // Sin un fondo, el ratón solo se detecta justo encima de la línea.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Data is not { } data || Bounds.Width < 160 || data.To <= data.From) return;
        var all = data.Lines.SelectMany(l => l.Points).Where(p => p.Y is not null).Select(p => p.Y!.Value).DefaultIfEmpty(0).ToArray();
        var (low, high, step) = Scale(all.Min(), all.Max(), data.Unit);
        double X(double x) => Left + (x - data.From) / (data.To - data.From) * (PlotRight - Left);
        double Y(double y) => Bounds.Height - Bottom - (y - low) / (high - low) * (Bounds.Height - Top - Bottom);

        var hairline = new Pen(Grid, 1);
        for (var value = low; value <= high + step / 2; value += step)
        {
            var y = Math.Round(Y(value)) + 0.5;
            context.DrawLine(hairline, new Point(Left, y), new Point(PlotRight, y));
            var text = Text(Wording.Number(value), Label);
            context.DrawText(text, new Point(Left - 8 - text.Width, y - text.Height / 2));
        }

        const int marks = 4;
        for (var i = 0; i <= marks; i++)
        {
            var x = data.From + (data.To - data.From) * i / marks;
            var text = Text(data.Label(x), Label);
            context.DrawText(text, new Point(Math.Clamp(X(x) - text.Width / 2, 0, Bounds.Width - text.Width), Bounds.Height - text.Height));
        }

        var names = new List<double>();
        foreach (var line in data.Lines.OrderBy(l => l.IsMain))
        {
            var pen = new Pen(line.IsMain ? Line : Label, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            var shape = new StreamGeometry();
            using (var draw = shape.Open())
            {
                var open = false;
                foreach (var (x, y) in line.Points)
                {
                    if (y is not { } value)
                    {
                        if (open) draw.EndFigure(false);
                        open = false;
                        continue;
                    }

                    var point = new Point(X(x), Y(value));
                    if (open) draw.LineTo(point);
                    else draw.BeginFigure(point, false);
                    open = true;
                }

                if (open) draw.EndFigure(false);
            }

            context.DrawGeometry(null, pen, shape);
            if (data.Lines.Count < 2 || line.Points.LastOrDefault(p => p.Y is not null) is not { Y: { } last } end) continue;
            // Si las dos líneas acaban casi juntas, los nombres se separan.
            var name = Text(line.Name, line.IsMain ? Ink : Label);
            var at = Y(last) - name.Height / 2;
            if (names.Any(n => Math.Abs(n - at) < name.Height)) at = names[0] + (at >= names[0] ? name.Height : -name.Height);
            names.Add(at);
            context.DrawText(name, new Point(X(end.X) + 8, at));
        }

        if (IsFocused) context.DrawRectangle(null, new Pen(Line, 2), new Rect(1, 1, Bounds.Width - 2, Bounds.Height - 2), 6, 6);
        if (_cursor is not { } cursor || Values(data, cursor) is not { Count: > 0 } values) return;
        var at0 = X(values[0].X);
        context.DrawLine(new Pen(Label, 1), new Point(at0, Top), new Point(at0, Bounds.Height - Bottom));
        foreach (var value in values) context.DrawEllipse(value.Line.IsMain ? Line : Label, new Pen(Surface, 2), new Point(X(value.X), Y(value.Y)), 5, 5);
        var rows = values.Select(v => Text(v.Text, Ink)).Prepend(Text(data.Label(values[0].X), Label)).ToArray();
        var box = new Size(rows.Max(r => r.Width) + 20, rows.Sum(r => r.Height) + 12);
        var corner = new Point(at0 + 12 + box.Width > Bounds.Width ? at0 - 12 - box.Width : at0 + 12, Top);
        context.DrawRectangle(Surface, new Pen(Label, 1), new Rect(corner, box), 8, 8);
        var top = corner.Y + 6;
        foreach (var row in rows)
        {
            context.DrawText(row, new Point(corner.X + 10, top));
            top += row.Height;
        }
    }

    /// <summary>Límites redondos, con margen para que una variación mínima no parezca enorme.</summary>
    internal static (double Low, double High, double Step) Scale(double low, double high, string unit)
    {
        var least = unit == "RPM" ? 500 : 20;
        if (unit is "RPM" or "%") low = Math.Min(low, 0);
        if (high - low < least) (low, high) = (Math.Max(0, (low + high - least) / 2), Math.Max(0, (low + high - least) / 2) + least);
        var raw = (high - low) / 4;
        var power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 5, 10 }.Select(n => n * power).First(n => n >= raw);
        return (Math.Floor(low / step) * step, Math.Ceiling(high / step) * step, step);
    }

    private static FormattedText Text(string text, IBrush? brush) => new(text, Texts.Culture, FlowDirection.LeftToRight,
        new Typeface(new FontFamily("avares://VentilOS.App/Assets/Fonts#Figtree")), 13, brush);
}
