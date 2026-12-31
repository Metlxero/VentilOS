using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Controls;
using VentilOS.App.Services;
using VentilOS.Core.Monitoring;

namespace VentilOS.App.ViewModels;

/// <summary>Una gráfica del historial, con su lista para elegir qué mostrar.</summary>
public sealed partial class HistoryPanel : ObservableObject
{
    private readonly History _history;
    private readonly Func<HistorySeries, bool> _which;
    private TimeSpan _range;

    public HistoryPanel(History history, Func<HistorySeries, bool> which, TimeSpan range)
    {
        (_history, _which, _range) = (history, which, range);
        Refresh(range);
    }

    [ObservableProperty] public partial IReadOnlyList<HistorySeries> Choices { get; set; } = [];
    [ObservableProperty] public partial HistorySeries? Selected { get; set; }
    [ObservableProperty] public partial ChartData? Data { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial bool HasChoices { get; set; }

    partial void OnSelectedChanged(HistorySeries? value) => Draw();

    public void Refresh(TimeSpan range)
    {
        _range = range;
        HistorySeries[] choices = [.. _history.Series.Where(_which)];
        if (!choices.SequenceEqual(Choices))
        {
            var selected = Selected?.Id;
            Choices = choices;
            HasChoices = choices.Length > 0;
            Selected = choices.FirstOrDefault(c => c.Id == selected) ?? choices.FirstOrDefault();
        }

        Draw();
    }

    private void Draw()
    {
        if (Selected is not { } series) return;
        var points = _history.Read(series.Id, _range);
        if (points.Count == 0) return;
        var end = points[^1].Time;
        Data = new ChartData([new ChartLine(series.Name, [.. points.Select(p => ((p.Time - end).TotalSeconds, p.Value))])], series.Unit,
            -_range.TotalSeconds, 0, x => end.AddSeconds(x).ToLocalTime().ToString("t", Texts.Culture));
        double[] values = [.. points.Where(p => p.Value is not null).Select(p => p.Value!.Value)];
        Summary = values.Length == 0 ? Texts.Get("history.nodata")
            : Texts.Format("history.summary", Wording.Number(values.Min()), Wording.Number(values.Average()), Wording.Number(values.Max()), series.Unit);
    }
}

public sealed partial class HistoryViewModel : ObservableObject
{
    private readonly ControlService _service;
    private readonly Companion _companion;
    private int _points = -1;

    public HistoryViewModel(ControlService service, Companion companion)
    {
        (_service, _companion) = (service, companion);
        Ranges = [new(TimeSpan.FromMinutes(10), Texts.Get("history.10m")), new(TimeSpan.FromHours(1), Texts.Get("history.1h")), new(TimeSpan.FromHours(24), Texts.Get("history.24h"))];
        Range = Ranges[0];
        Temperatures = new HistoryPanel(companion.History, s => s.Unit == "°C", Range.Value);
        Fans = new HistoryPanel(companion.History, s => s.Unit != "°C", Range.Value);
        Update();
        ShowResult();
    }

    public IReadOnlyList<Choice<TimeSpan>> Ranges { get; }
    public HistoryPanel Temperatures { get; }
    public HistoryPanel Fans { get; }
    [ObservableProperty] public partial Choice<TimeSpan> Range { get; set; }
    [ObservableProperty] public partial string? Message { get; set; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsIdle))] public partial bool IsTesting { get; set; }
    public bool IsIdle => !IsTesting;
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string TestStatus { get; set; } = "";
    [ObservableProperty] public partial string? Problem { get; set; }
    [ObservableProperty] public partial string? Result { get; set; }
    [ObservableProperty] public partial IReadOnlyList<string> Hints { get; set; } = [];
    [ObservableProperty] public partial ChartData? Comparison { get; set; }

    partial void OnRangeChanged(Choice<TimeSpan> value)
    {
        Temperatures?.Refresh(value.Value);
        Fans?.Refresh(value.Value);
    }

    public string Csv() => _companion.History.ToCsv();

    [RelayCommand] private void Start()
    {
        Problem = null;
        _companion.StartTest();
        Update();
    }

    [RelayCommand] private void Stop()
    {
        _companion.StopTest();
        Update();
    }

    public void Update()
    {
        var points = _companion.History.Series.Count == 0 ? 0 : _companion.History.Read(_companion.History.Series[0].Id, TimeSpan.FromSeconds(20)).LastOrDefault().Time.GetHashCode();
        if (points != _points)
        {
            _points = points;
            Temperatures.Refresh(Range.Value);
            Fans.Refresh(Range.Value);
        }

        var test = _companion.Test;
        var testing = test is { Phase: ThermalPhase.Resting or ThermalPhase.Working };
        Progress = (test?.Progress ?? 0) * 100;
        TestStatus = Texts.Get(test?.Phase == ThermalPhase.Working ? "test.thermal.working" : "test.thermal.resting");
        if (IsTesting && !testing && test is not null)
        {
            Problem = test.Phase switch
            {
                ThermalPhase.TooHot => Texts.Get("test.thermal.toohot"),
                ThermalPhase.NoReadings => Texts.Get("test.thermal.noreadings"),
                _ => null,
            };
            ShowResult();
        }

        IsTesting = testing;
    }

    private void ShowResult()
    {
        var results = _service.Config.ThermalResults;
        if (results.Count == 0) return;
        var (now, before) = (results[^1], results.Count > 1 ? results[^2] : null);
        Result = before is null
            ? Texts.Format("test.thermal.result", Wording.Number(now.Final), Wording.Number(now.Rest))
            : Texts.Format("test.thermal.compare", Wording.Number(now.Final), Wording.Number(before.Final), before.Date.ToLocalTime().ToString("d", Texts.Culture));
        Hints = [.. Diagnosis.Read(now, before).Select(h => Texts.Get("hint." + h.ToString().ToLowerInvariant()))];
        static ChartLine Line(string name, ThermalResult result, bool main) =>
            new(name, [.. result.Temperatures.Select((t, i) => (i * ThermalTest.Step.TotalSeconds, (double?)t))], main);
        Comparison = new ChartData(before is null ? [Line("", now, true)] : [Line(Texts.Get("test.thermal.now"), now, true), Line(Texts.Get("test.thermal.before"), before, false)],
            "°C", 0, ThermalTest.Work.TotalSeconds, x => $"{(int)x / 60}:{(int)x % 60:00}");
    }
}
