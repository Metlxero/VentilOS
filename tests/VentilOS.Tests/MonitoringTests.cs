using VentilOS.Core.Automation;
using VentilOS.Core.Control;
using VentilOS.Core.Monitoring;
using VentilOS.Simulator;

namespace VentilOS.Tests;

public class MonitoringTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void History_keeps_a_day_and_exports_it()
    {
        var clock = new SimulatedClock();
        using var session = new ControlSession(new SimulatedHardware(SimulatedMachine.Desktop, clock), clock, true, new ControlPlan());
        var history = new History();
        for (var i = 0; i < 100; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            session.Tick();
            history.Add(session.State().Engine);
        }

        var fan = history.Series.First(s => s.Unit == "RPM");
        Assert.InRange(history.Read(fan.Id, TimeSpan.FromHours(1)).Count, 9, 11);
        Assert.InRange(history.Read(fan.Id, TimeSpan.FromSeconds(30)).Count, 3, 4);
        Assert.Empty(history.Read("otro", TimeSpan.FromHours(1)));
        var lines = history.ToCsv().TrimEnd().Split('\n');
        Assert.InRange(lines.Length, 10, 12);
        Assert.All(lines.Skip(1), l => Assert.Equal(history.Series.Count, l.Count(c => c == ',')));

        var state = session.State().Engine;
        for (var i = 1; i < 9000; i++) history.Add(state with { Timestamp = state.Timestamp.AddSeconds(10 * i) });
        Assert.Equal(8640, history.Read(fan.Id, TimeSpan.FromDays(9)).Count);
    }

    [Fact]
    public void Names_cannot_become_formulas_in_a_spreadsheet()
    {
        var clock = new SimulatedClock();
        using var session = new ControlSession(new SimulatedHardware(SimulatedMachine.Desktop, clock), clock, true, new ControlPlan());
        session.Tick();
        var history = new History();
        history.Add(session.State().Engine, _ => "=HYPERLINK(\"x\")");
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\") (RPM)\"", history.ToCsv());
    }

    private static ThermalTest Run(Func<int, double?> temperature, double rpm = 2000, int seconds = 215, double critical = 90)
    {
        var test = new ThermalTest(critical);
        for (var i = 0; i < seconds; i++) test.Update(Start.AddSeconds(i), temperature(i), rpm);
        return test;
    }

    private static double Curve(int second, double top) => second < 30 ? 45 : top - (top - 45) * Math.Exp(-(second - 30) / 40.0);

    [Fact]
    public void Thermal_test_measures_rest_peak_and_final()
    {
        var result = Run(i => Curve(i, 75)).Result!;
        Assert.Equal(45, result.Rest);
        Assert.InRange(result.Final, 73, 75);
        Assert.Equal(37, result.Temperatures.Count);
        Assert.Equal(2000, result.Rpm);
    }

    [Fact]
    public void Thermal_test_stops_when_hot_or_blind()
    {
        Assert.Equal(ThermalPhase.TooHot, Run(i => Curve(i, 100)).Phase);
        Assert.Equal(ThermalPhase.NoReadings, Run(i => i > 60 ? null : Curve(i, 70)).Phase);
        var asleep = Run(i => Curve(i, 70), seconds: 60);
        asleep.Update(Start.AddHours(2), 50, 2000);
        Assert.Equal(ThermalPhase.NoReadings, asleep.Phase);
    }

    [Fact]
    public void Diagnosis_only_reports_what_the_numbers_show()
    {
        var clean = Run(i => Curve(i, 70)).Result!;
        Assert.Equal([Hint.NothingUnusual], Diagnosis.Read(clean, clean));
        Assert.Equal([Hint.HotterThanBefore], Diagnosis.Read(Run(i => Curve(i, 82)).Result!, clean));
        Assert.Equal([Hint.CoolerThanBefore], Diagnosis.Read(clean, Run(i => Curve(i, 82)).Result!));
        Assert.Equal([Hint.SlowerFan], Diagnosis.Read(Run(i => Curve(i, 82), rpm: 1200).Result!, clean));
        Assert.Contains(Hint.QuickRise, Diagnosis.Read(Run(i => i < 31 ? 40 : 80).Result!, null));
        Assert.Contains(Hint.HotAtRest, Diagnosis.Read(Run(i => i < 31 ? 68 : 80).Result!, null));
    }

    [Fact]
    public void Alert_waits_and_does_not_nag()
    {
        var alert = new TemperatureAlert();
        var told = Enumerable.Range(0, 900).Count(i => alert.Update(Start.AddSeconds(i), 88, 85));
        Assert.Equal(2, told);
        var brief = new TemperatureAlert();
        Assert.DoesNotContain(true, Enumerable.Range(0, 100).Select(i => brief.Update(Start.AddSeconds(i), i % 8 == 0 ? 60 : 88, 85)));
    }

    private static readonly ProfileRule[] Rules =
    [
        new("noche", RuleKind.Hours, "silent", From: new TimeOnly(22, 0), To: new TimeOnly(7, 0)),
        new("bateria", RuleKind.Battery, "silent"),
        new("juego", RuleKind.Program, "gaming", Program: "juego"),
    ];

    private static Surroundings At(int hour, bool? battery = false, params string[] programs) =>
        new(programs.ToHashSet(StringComparer.OrdinalIgnoreCase), battery, new TimeOnly(hour, 0));

    [Fact]
    public void Rules_have_an_order_and_cross_midnight()
    {
        Assert.Equal("noche", ProfileRules.Match(Rules, At(23))!.Id);
        Assert.Equal("noche", ProfileRules.Match(Rules, At(3))!.Id);
        Assert.Null(ProfileRules.Match(Rules, At(12, battery: null)));
        Assert.Equal("juego", ProfileRules.Match(Rules, At(23, true, "JUEGO"))!.Id);
        Assert.Equal("bateria", ProfileRules.Match(Rules, At(23, true))!.Id);
    }

    [Fact]
    public void Previous_profile_comes_back_unless_the_person_chose_another()
    {
        var rules = new ProfileRules();
        Assert.Null(rules.Update(Rules, At(12), "balanced"));
        Assert.Equal("gaming", rules.Update(Rules, At(12, false, "juego"), "balanced"));
        Assert.Null(rules.Update(Rules, At(12, false, "juego"), "gaming"));
        Assert.Equal("balanced", rules.Stop("gaming"));
        Assert.Equal("balanced", rules.Update(Rules, At(12), "gaming"));

        Assert.Equal("gaming", rules.Update(Rules, At(12, false, "juego"), "balanced"));
        // La persona pulsa Máximo durante el juego.
        Assert.Null(rules.Update(Rules, At(12, false, "juego"), "maximum"));
        Assert.Null(rules.Stop("maximum"));
        Assert.Null(rules.Update(Rules, At(12), "maximum"));
        // De una regla a otra se recuerda el perfil original.
        Assert.Equal("gaming", rules.Update(Rules, At(12, true, "juego"), "balanced"));
        Assert.Equal("silent", rules.Update(Rules, At(12, true), "gaming"));
        Assert.Equal("balanced", rules.Update(Rules, At(12), "silent"));
    }
}
