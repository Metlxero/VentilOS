using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using VentilOS.App.Controls;
using VentilOS.App.Services;
using VentilOS.App.ViewModels;
using VentilOS.Core.Configuration;
using VentilOS.Core.Control;
using VentilOS.Core.Hardware;
using VentilOS.Simulator;

namespace VentilOS.App.Tests;

public class BehaviorTests
{
    private static HomeViewModel Home(Stage stage) => Assert.IsType<HomeViewModel>(stage.Shell.Content);

    private static void Click(Stage stage, Control control, Point? at = null)
    {
        control.BringIntoView();
        stage.Settle();
        var point = control.TranslatePoint(at ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), stage.Window)!.Value;
        stage.Window.MouseDown(point, MouseButton.Left);
        stage.Window.MouseUp(point, MouseButton.Left);
        stage.Settle();
    }

    private static T Find<T>(Stage stage, Func<T, bool> match) where T : Control =>
        stage.Window.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && match(c));

    [AvaloniaFact]
    public void Pressing_a_key_changes_the_fan_and_is_remembered()
    {
        using var stage = new Stage();
        Click(stage, Find<ToggleButton>(stage, b => Equals(b.Content, "Máximo")));
        stage.Run(1);
        Assert.Equal(100, stage.Service.Simulation!.PercentOf("cpu.fan"));
        Assert.Equal(["Máximo"], stage.Window.GetVisualDescendants().OfType<ToggleButton>()
            .Where(b => b.Classes.Contains("key") && b.IsChecked == true).Select(b => (string)b.Content!));

        // Pulsar la misma tecla otra vez no la suelta.
        Click(stage, Find<ToggleButton>(stage, b => Equals(b.Content, "Máximo")));
        Assert.True(Find<ToggleButton>(stage, b => Equals(b.Content, "Máximo")).IsChecked);
        Assert.Equal(BuiltInProfiles.MaximumId, stage.Service.Config.ActiveProfileId);
    }

    [AvaloniaFact]
    public void Automatic_key_returns_the_fans()
    {
        using var stage = new Stage().Run(2);
        Assert.False(stage.Service.Simulation!.IsAutomatic("cpu.fan"));
        Click(stage, Find<ToggleButton>(stage, b => Equals(b.Content, "Automático")));
        stage.Run(1);
        Assert.All(stage.Service.Simulation!.Fans, f => Assert.True(stage.Service.Simulation!.IsAutomatic(f.Id)));
    }

    [AvaloniaFact]
    public void Without_permission_nothing_moves()
    {
        using var stage = new Stage(allow: false);
        Assert.IsType<WelcomeViewModel>(stage.Shell.Content);
        Click(stage, Find<Button>(stage, b => Equals(b.Content, Texts.Get("welcome.look"))));
        stage.Run(30);
        Assert.True(Home(stage).ShowPermission);
        Assert.Empty(stage.Service.Simulation!.Writes);
    }

    [AvaloniaFact]
    public void Problems_are_explained_in_plain_words()
    {
        using var stage = new Stage().Run(2);
        Assert.Null(Home(stage).AlertTitle);

        stage.Service.Simulation!.BlockFan("cpu.fan");
        stage.Run(9);
        Assert.Equal(Texts.Get("alert.stalled.title"), Home(stage).AlertTitle);
        Assert.StartsWith("Ventilador del procesador", Home(stage).AlertBody);
        Assert.Equal(0, Home(stage).Speed);
        stage.Service.Simulation!.BlockFan("cpu.fan", false);
        stage.Run(3);
        Assert.Null(Home(stage).AlertTitle);

        foreach (var id in new[] { "cpu.package", "cpu.core1", "cpu.core2" }) stage.Service.Simulation!.RemoveSensor(id);
        stage.Run(2);
        Assert.Equal(Texts.Get("alert.safe.title"), Home(stage).AlertTitle);
    }

    [AvaloniaFact]
    public void Trial_can_be_kept_undone_or_left_to_expire()
    {
        using var stage = new Stage().Go(Section.Details);
        var fan = Assert.IsType<DetailsViewModel>(stage.Shell.Content).SelectedFan!;
        fan.IsFixed = true;
        fan.Percent = 80;
        stage.Settle();
        Click(stage, Find<Button>(stage, b => Equals(b.Content, "Probar")));
        Assert.True(stage.Shell.IsTrying);
        Click(stage, Find<Button>(stage, b => Equals(b.Content, "Deshacer")));
        Assert.False(stage.Shell.IsTrying);
        Assert.True(fan.IsCurve);

        fan.IsFixed = true;
        fan.TryCommand.Execute(null);
        stage.Run(16);
        Assert.False(stage.Shell.IsTrying);
        Assert.True(fan.IsCurve);

        fan.IsFixed = true;
        fan.TryCommand.Execute(null);
        stage.Settle();
        Click(stage, Find<Button>(stage, b => Equals(b.Content, "Conservar")));
        stage.Run(20);
        Assert.Equal(80, stage.Service.Simulation!.PercentOf("cpu.fan"));
        Assert.Equal(ControlService.CustomId, stage.Service.Config.ActiveProfileId);
        stage.Go(Section.Home);
        Assert.DoesNotContain(Home(stage).Keys, k => k.IsPressed);
    }

    [AvaloniaFact]
    public void Advanced_fan_tools_work_from_details()
    {
        using var stage = new Stage().Go(Section.Details);
        stage.Service.Simulation!.Load = 5;
        stage.Run(40);
        FanEditor Editor() => Assert.IsType<DetailsViewModel>(stage.Shell.Content).SelectedFan!;
        Editor().MeasureCommand.Execute(null);
        stage.Run(1);
        Assert.True(Editor().IsRunning);
        stage.Shot("22-midiendo").Run(150);
        Assert.False(Editor().IsRunning);
        Assert.NotNull(Editor().MeasuredText);

        Editor().IsQuiet = true;
        Editor().Limit = 65;
        Editor().TryCommand.Execute(null);
        stage.Run(1).Shot("23-silencioso");
        stage.Service.Keep(Editor().Id);
        Assert.Equal(65, Assert.IsType<QuietSetting>(stage.Service.SettingOf(Editor().Id)).Limit);

        Editor().IsPump = true;
        Assert.Equal(FanKind.Pump, stage.Service.Fans[0].Kind);
        Assert.Equal(50, Editor().Floor);
        Assert.False(Editor().CanMeasure);

        stage.Service.Simulation.SetSensor("cpu.package", 80);
        stage.Run(1);
        Editor().IdentifyCommand.Execute(null);
        Assert.Equal(Texts.Get("refusal.hot"), stage.Shell.Refusal);
    }

    [AvaloniaFact]
    public void Curve_can_be_edited_with_mouse_and_keyboard()
    {
        var editor = new CurveEditor { Width = 640, Height = 260, Points = [new(40, 30), new(60, 50), new(80, 100)] };
        var window = new Window { Width = 640, Height = 260, Content = editor };
        window.Show();

        // Arrastrar más allá del punto siguiente nunca rompe la curva.
        Point At(double t, double p) => new(40 + (t - 20) / 80 * 588, 12 + (100 - p) / 100 * 220);
        window.MouseDown(At(60, 50), MouseButton.Left);
        window.MouseMove(At(95, 5));
        window.MouseUp(At(95, 5), MouseButton.Left);
        Assert.Equal(new CurvePoint(79, 30), editor.Points[1]);
        _ = new FanCurve(editor.Points);

        Assert.True(editor.IsFocused);
        window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        Assert.Equal(new CurvePoint(79, 31), editor.Points[1]);
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Equal(2, editor.Points.Count);
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Assert.Equal(2, editor.Points.Count);

        window.MouseDown(At(60, 65), MouseButton.Left);
        window.MouseUp(At(60, 65), MouseButton.Left);
        window.MouseDown(At(60, 65), MouseButton.Left);
        window.MouseUp(At(60, 65), MouseButton.Left);
        Assert.Equal(3, editor.Points.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void Profiles_can_be_saved_applied_and_deleted()
    {
        using var stage = new Stage().Go(Section.Details);
        stage.Service.SaveProfile("  Noche  ");
        stage.Settle();
        var details = Assert.IsType<DetailsViewModel>(stage.Shell.Content);
        Assert.Equal("Noche", details.SelectedProfile!.Name);
        Assert.True(details.CanDelete);
        details.DeleteProfileCommand.Execute(null);
        stage.Settle();
        Assert.Equal(ControlService.AutomaticId, stage.Service.Config.ActiveProfileId);
        Assert.Empty(stage.Service.CustomProfiles);
    }

    [AvaloniaFact]
    public void Invalid_backup_changes_nothing()
    {
        using var stage = new Stage().Go(Section.Settings);
        var before = ConfigStore.Export(stage.Service.Config);
        var settings = Assert.IsType<SettingsViewModel>(stage.Shell.Content);
        settings.Import("{ no es json");
        Assert.Equal(Texts.Get("settings.importfailed"), settings.Message);
        Assert.Equal(before, ConfigStore.Export(stage.Service.Config));
    }

    [AvaloniaFact]
    public void Switching_machine_asks_again()
    {
        using var stage = new Stage();
        stage.Service.SwitchMachine(SimulatedMachine.LockedLaptop);
        stage.Settle();
        Assert.False(Assert.IsType<WelcomeViewModel>(stage.Shell.Content).CanControl);
        Assert.False(stage.Service.HasPermission);
    }

    /// <summary>Al cambiar de idioma la ventana se rehace directamente en Ajustes.</summary>
    [AvaloniaFact]
    public void Shell_can_open_on_any_section()
    {
        using var stage = new Stage();
        foreach (var section in Enum.GetValues<Section>())
        {
            using var shell = new ShellViewModel(stage.Service, _ => { }, _ => { }, stage.Companion, section);
            Assert.Equal(section, shell.Page);
            Assert.NotNull(shell.Content);
        }
    }

    [AvaloniaFact]
    public void Every_visible_control_has_a_name_for_screen_readers()
    {
        foreach (var section in Enum.GetValues<Section>())
        {
            using var stage = new Stage(height: 1800).Go(section);
            var unnamed = stage.Window.GetVisualDescendants().OfType<Control>()
                .Where(c => c is Slider or ComboBox or NumericUpDown or TextBox or CurveEditor or LineChart or AutoCompleteBox or ListBox
                            && c.IsEffectivelyVisible && c.TemplatedParent is null
                            && string.IsNullOrEmpty(AutomationProperties.GetName(c)))
                .Select(c => $"{section}: {c.GetType().Name}");
            Assert.Empty(unnamed);
        }
    }

    [Fact]
    public void Spanish_is_used_unless_english_is_chosen()
    {
        Texts.Use(null);
        Assert.False(Texts.IsEnglish);
        Texts.Use("en");
        Assert.True(Texts.IsEnglish);
        Texts.Use("es");
    }

    /// <summary>Con cualquier color del sistema, incluso blanco, negro o amarillo, el texto se lee.</summary>
    [Theory]
    [InlineData("#0078D4"), InlineData("#A550A7"), InlineData("#FFC700"), InlineData("#FFFFFF"), InlineData("#000000"), InlineData("#8C8C8C"), InlineData("#00FF00"), InlineData("#0000FF")]
    public void System_color_is_always_readable(string color)
    {
        var system = Avalonia.Media.Color.Parse(color);
        foreach (var (palette, surface) in new[] { (Palette.Light(system), Palette.LightRaised), (Palette.Dark(system), Palette.DarkRaised) })
        {
            Assert.True(Palette.Contrast(palette.Accent, surface) >= Palette.ReadableContrast);
            Assert.True(Palette.Contrast(palette.Accent, palette.OnAccent) >= Palette.ReadableContrast);
            Assert.True(Palette.Contrast(palette.Hover, palette.OnAccent) >= Palette.ReadableContrast);
        }
    }

    [Fact]
    public void Texts_are_complete_in_both_languages()
    {
        foreach (var key in Texts.Keys)
        {
            var (spanish, english) = Texts.Both(key);
            Assert.False(string.IsNullOrWhiteSpace(spanish) || string.IsNullOrWhiteSpace(english), key);
            Assert.Equal(Regex.Count(spanish, @"\{\d\}"), Regex.Count(english, @"\{\d\}"));
        }
    }

    [Fact]
    public void Heat_level_does_not_flicker_around_a_threshold()
    {
        var level = Wording.Level(ComponentKind.Cpu, 68);
        Assert.Equal(HeatLevel.Warm, level);
        Assert.Equal(HeatLevel.Warm, Wording.Level(ComponentKind.Cpu, 66, level));
        Assert.Equal(HeatLevel.Cool, Wording.Level(ComponentKind.Cpu, 64, level));
        Assert.Equal(HeatLevel.Cool, Wording.Level(ComponentKind.Cpu, 66, HeatLevel.Cool));
    }
}
