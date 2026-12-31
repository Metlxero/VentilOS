using Avalonia.Headless.XUnit;
using VentilOS.App.Controls;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.App.Views;
using VentilOS.Core.Automation;
using VentilOS.Core.Control;
using VentilOS.Core.Monitoring;
using VentilOS.Simulator;

namespace VentilOS.App.Tests;

public class ExtrasTests
{
    [AvaloniaFact]
    public void History_and_heat_test_are_shown_and_compared()
    {
        using var stage = new Stage(height: 1500).Go(Section.History);
        var history = (HistoryViewModel)stage.Shell.Content!;
        stage.Run(120);
        Assert.True(history.Temperatures.HasChoices);
        Assert.NotNull(history.Fans.Data);
        for (var i = 0; i < 2; i++)
        {
            history.StartCommand.Execute(null);
            stage.Run(5);
            Assert.True(history.IsTesting);
            stage.Run(60);
            Assert.Equal(100, stage.Service.Simulation!.Load);
            stage.Run(150);
            Assert.False(history.IsTesting);
            Assert.NotEqual(100, stage.Service.Simulation.Load);
            // La segunda vez, con más ventilación.
            stage.Service.Apply(BuiltInProfiles.MaximumId);
            stage.Run(120);
        }

        Assert.Equal(2, stage.Service.Config.ThermalResults.Count);
        Assert.Equal(2, history.Comparison!.Lines.Count);
        Assert.NotEmpty(history.Hints);
        stage.Shot("30-historial");
    }

    [AvaloniaFact]
    public void Stopping_the_heat_test_frees_the_computer()
    {
        using var stage = new Stage().Go(Section.History);
        var history = (HistoryViewModel)stage.Shell.Content!;
        history.StartCommand.Execute(null);
        stage.Run(60);
        history.StopCommand.Execute(null);
        Assert.NotEqual(100, stage.Service.Simulation!.Load);
        Assert.Empty(stage.Service.Config.ThermalResults);
    }

    [AvaloniaFact]
    public void Rules_are_added_in_settings_and_change_the_profile()
    {
        using var stage = new Stage(height: 1900).Go(Section.Settings);
        var rules = ((SettingsViewModel)stage.Shell.Content!).Automation;
        rules.AddCommand.Execute(null);
        Assert.NotNull(rules.Problem);
        rules.Program = "juego.exe";
        rules.Profile = rules.Profiles.First(p => p.Value == BuiltInProfiles.MaximumId);
        rules.AddCommand.Execute(null);
        Assert.Null(rules.Problem);
        Assert.Equal("juego", stage.Service.Config.Rules.Single().Program);
        stage.Shot("31-ajustes");

        stage.Desktop.Now = new Surroundings(new HashSet<string> { "juego" }, null, new TimeOnly(12, 0));
        stage.Run(8);
        Assert.Equal(BuiltInProfiles.MaximumId, stage.Service.Config.ActiveProfileId);
        stage.Desktop.Now = new Surroundings(new HashSet<string>(), null, new TimeOnly(12, 0));
        stage.Run(8);
        Assert.Equal(BuiltInProfiles.BalancedId, stage.Service.Config.ActiveProfileId);
        rules.RemoveCommand.Execute(stage.Service.Config.Rules[0].Id);
        Assert.Empty(rules.Rules);
    }

    [AvaloniaFact]
    public void Without_permission_rules_do_nothing()
    {
        using var stage = new Stage(allow: false);
        stage.Service.Save(stage.Service.Config with { Rules = [new ProfileRule("a", RuleKind.Battery, BuiltInProfiles.MaximumId)] });
        stage.Desktop.Now = new Surroundings(new HashSet<string>(), true, new TimeOnly(12, 0));
        stage.Run(10);
        Assert.Empty(stage.Service.Simulation!.Writes);
    }

    [AvaloniaFact]
    public void Heat_is_announced_once()
    {
        using var stage = new Stage(SimulatedMachine.LockedLaptop, allow: false);
        var told = 0;
        stage.Companion.Hot += _ => told++;
        var processor = stage.Service.Sensors.First(s => s is { Component: Core.Hardware.ComponentKind.Cpu, IsPrimary: true });
        stage.Service.Simulation!.SetSensor(processor.Id, 88);
        stage.Run(60);
        Assert.InRange(told, 0, 1);
        // Un valor idéntico durante mucho tiempo se toma por un sensor detenido, así que se mueve un poco.
        for (var i = 0; i < 30; i++)
        {
            stage.Service.Simulation.SetSensor(processor.Id, 88 + i % 2);
            stage.Run(1);
        }

        Assert.Equal(1, told);
        var notice = new NoticeWindow("Título", "Texto");
        notice.Show();
        notice.Close();
        var overlay = new OverlayWindow { Text = "72 °C" };
        overlay.Show();
        overlay.Close();
    }

    [Fact]
    public async Task Plugin_runs_apart_only_when_allowed_and_unchanged()
    {
        if (OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("ventilos-plug-").FullName;
        try
        {
            var path = Directory.CreateDirectory(Path.Combine(folder, "eco")).FullName;
            var script = Path.Combine(path, "eco.sh");
            File.WriteAllText(script, "#!/bin/sh\nread line\necho 'esto no es JSON'\necho '{\"profile\":\"silent\"}'\nsleep 30\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllText(Path.Combine(path, "plugin.json"), """{"name":"Eco","command":"eco.sh"}""");
            var outside = Directory.CreateDirectory(Path.Combine(folder, "malo")).FullName;
            File.WriteAllText(Path.Combine(outside, "plugin.json"), """{"name":"Malo","command":"../eco/eco.sh"}""");

            var asked = new TaskCompletionSource<string>();
            using var host = new PluginHost(folder, p => asked.TrySetResult(p));
            var plugin = Assert.Single(host.Find());
            host.Use(new Dictionary<string, string> { ["eco"] = "OTRA" });
            host.Send(new { Profile = "balanced" });
            await Task.Delay(300, TestContext.Current.CancellationToken);
            Assert.False(asked.Task.IsCompleted);
            host.Use(new Dictionary<string, string> { ["eco"] = plugin.Hash });
            host.Send(new { Profile = "balanced" });
            Assert.Equal("silent", await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            File.AppendAllText(script, "#");
            Assert.NotEqual(plugin.Hash, host.Find()[0].Hash);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(52, 53, "°C"), InlineData(30, 98, "°C"), InlineData(0, 0, "RPM"), InlineData(800, 5400, "RPM"), InlineData(40, 60, "%")]
    public void Chart_scale_contains_the_data_with_round_steps(double low, double high, string unit)
    {
        var scale = LineChart.Scale(low, high, unit);
        Assert.True(scale.Low <= low && scale.High >= high && scale.Low >= 0);
        Assert.InRange((scale.High - scale.Low) / scale.Step, 2, 7);
    }
}
