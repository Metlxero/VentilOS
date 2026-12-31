using Avalonia.Headless.XUnit;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Core.Laptops;
using VentilOS.Simulator;

namespace VentilOS.App.Tests;

/// <summary>Laptops que solo cambian entre los modos del fabricante.</summary>
public class ModesTests
{
    private const string Fan = LenovoModes.FanId;

    private static void Press(Stage stage, string id)
    {
        ((HomeViewModel)stage.Shell.Content!).Keys.Single(k => k.Id == id).PressCommand.Execute(null);
        stage.Run(2);
    }

    private static string Pressed(Stage stage) => ((HomeViewModel)stage.Shell.Content!).Keys.Single(k => k.IsPressed).Id;

    [AvaloniaFact]
    public void Tested_laptop_shows_its_three_modes()
    {
        using var stage = new Stage(SimulatedMachine.ModesLaptop, allow: false);
        ((WelcomeViewModel)stage.Shell.Content!).AllowCommand.Execute(null);
        stage.Settle();
        var review = Assert.IsType<ReviewViewModel>(stage.Shell.Content);
        Assert.Equal(Texts.Get("review.risk.modes"), review.Risk);
        Assert.Equal(3, review.Writes.Count);
        stage.Shot("30-modos-permiso");
        review.AcceptCommand.Execute(null);
        stage.Run(2);

        var home = Assert.IsType<HomeViewModel>(stage.Shell.Content);
        Assert.True(home.ShowKeys);
        Assert.False(home.ShowTest);
        Assert.Equal([ControlService.AutomaticId, BuiltInProfiles.SilentId, BuiltInProfiles.GamingId], home.Keys.Select(k => k.Id));
        Assert.Equal(ControlService.AutomaticId, Pressed(stage));
        Assert.NotNull(home.BigNumber);

        Press(stage, BuiltInProfiles.SilentId);
        Assert.Equal(FanMode.Quiet, stage.Service.Simulation!.ModeOf(Fan));
        Assert.False(stage.Shell.IsTrying);
        Assert.Equal(Texts.Get("fan.mode.quiet"), ((HomeViewModel)stage.Shell.Content!).Pace);
        stage.Shot("31-modos-silencio");

        stage.Service.Simulation.PressModeKey(Fan, FanMode.Performance);
        stage.Run(3);
        Assert.Equal(BuiltInProfiles.GamingId, Pressed(stage));
        Assert.Equal(BuiltInProfiles.GamingId, stage.Service.Config.ActiveProfileId);

        stage.Go(Section.Details).Shot("32-modos-detalles");
        var details = Assert.IsType<DetailsViewModel>(stage.Shell.Content);
        Assert.False(details.SelectedFan!.CanAdjust || details.CanUseProfiles);
        stage.Go(Section.History).Go(Section.Settings);
        Assert.Contains("modo Performance", ReportText.Create(stage.Service.Report!, stage.Service.State));
    }

    [AvaloniaFact]
    public void Sibling_laptop_tries_each_mode_until_one_is_kept()
    {
        using var stage = new Stage(SimulatedMachine.UntestedModesLaptop);
        var home = Assert.IsType<HomeViewModel>(stage.Shell.Content);
        Assert.Equal(Texts.Get("home.modes.untested"), home.ModesNote);
        Assert.Null(home.BigNumber);
        Press(stage, BuiltInProfiles.SilentId);
        Assert.True(stage.Shell.IsTrying);
        Assert.Equal(BuiltInProfiles.SilentId, Pressed(stage));
        stage.Shot("33-modos-sin-probar");
        stage.Run(16);
        Assert.False(stage.Shell.IsTrying);
        Assert.Equal(ControlService.AutomaticId, Pressed(stage));

        Press(stage, BuiltInProfiles.GamingId);
        stage.Shell.KeepCommand.Execute(null);
        stage.Run(20);
        Assert.Equal(FanMode.Performance, stage.Service.Simulation!.ModeOf(Fan));
        Assert.Equal(Texts.Get("home.modes"), ((HomeViewModel)stage.Shell.Content!).ModesNote);
        Press(stage, BuiltInProfiles.SilentId);
        Assert.False(stage.Shell.IsTrying);
    }

    [AvaloniaFact]
    public void Other_laptops_never_see_the_modes()
    {
        foreach (var machine in new[] { SimulatedMachine.Laptop, SimulatedMachine.LockedLaptop, SimulatedMachine.Desktop })
        {
            using var stage = new Stage(machine);
            var home = Assert.IsType<HomeViewModel>(stage.Shell.Content);
            Assert.Null(home.ModesNote);
            Assert.Equal(5, home.Keys.Count);
        }
    }

    [AvaloniaFact]
    public void Heat_warning_does_not_promise_full_speed()
    {
        using var stage = new Stage(SimulatedMachine.ModesLaptop, dark: true, width: 720);
        Press(stage, BuiltInProfiles.SilentId);
        stage.Service.Simulation!.SetSensor("cpu.package", 96);
        stage.Run(3);
        Assert.Equal(Texts.Get("alert.hot.modes.body"), ((HomeViewModel)stage.Shell.Content!).AlertBody);
        stage.Shot("34-modos-calor");
    }
}
