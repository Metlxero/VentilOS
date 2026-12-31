using Avalonia.Headless.XUnit;
using VentilOS.App.ViewModels;
using VentilOS.Simulator;

namespace VentilOS.App.Tests;

/// <summary>Dibuja cada pantalla en los estados que importan.</summary>
public class ScreenTests
{
    [AvaloniaFact]
    public void Welcome()
    {
        using var stage = new Stage(allow: false).Shot("01-bienvenida");
    }

    [AvaloniaFact]
    public void Home_light()
    {
        using var stage = new Stage(accent: "#A550A7").Run(60).Shot("02-inicio");
    }

    [AvaloniaFact]
    public void Home_dark_laptop()
    {
        using var stage = new Stage(SimulatedMachine.Laptop, dark: true, accent: "#A550A7").Run(60).Shot("03-inicio-oscuro-laptop");
    }

    [AvaloniaFact]
    public void Home_locked_laptop()
    {
        using var stage = new Stage(SimulatedMachine.LockedLaptop).Run(5).Shot("04-solo-lectura");
    }

    [AvaloniaFact]
    public void Home_critical()
    {
        using var stage = new Stage();
        stage.Service.Simulation!.SetSensor("cpu.package", 96);
        stage.Run(3).Shot("05-critico");
    }

    [AvaloniaFact]
    public void Home_worst_case_at_minimum_size()
    {
        using var stage = new Stage(SimulatedMachine.WorstCase, width: 720, height: 1100).Run(3).Shot("06-extremo");
    }

    [AvaloniaFact]
    public void Home_english_minimum_size()
    {
        using var stage = new Stage(language: "en", width: 720, height: 560).Run(3).Shot("07-ingles");
    }

    [AvaloniaFact]
    public void Home_empty()
    {
        using var stage = new Stage(SimulatedMachine.Empty).Run(3).Shot("08-vacio");
    }

    [AvaloniaFact]
    public void Details_curve()
    {
        using var stage = new Stage(height: 1500, accent: "#FFC700").Run(30).Go(Section.Details).Shot("09-detalles");
    }

    [AvaloniaFact]
    public void Details_worst_case_dark()
    {
        using var stage = new Stage(SimulatedMachine.WorstCase, dark: true, width: 720, height: 1700).Run(3).Go(Section.Details).Shot("10-detalles-extremo");
    }

    [AvaloniaFact]
    public void Trial_bar_and_stopped_fan()
    {
        using var stage = new Stage(dark: true);
        stage.Service.Simulation!.BlockFan("cpu.fan");
        stage.Run(8);
        stage.Service.Try("cpu.fan", new VentilOS.Core.Control.FixedSetting(60));
        stage.Run(3).Shot("12-detenido-y-prueba");
    }

    [AvaloniaFact]
    public void Settings()
    {
        using var stage = new Stage(height: 900).Go(Section.Settings).Shot("11-ajustes");
    }
}
