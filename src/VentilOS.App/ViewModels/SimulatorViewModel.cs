using CommunityToolkit.Mvvm.ComponentModel;
using VentilOS.App.Services;
using VentilOS.Simulator;

namespace VentilOS.App.ViewModels;

/// <summary>Barra de desarrollo para cambiar de equipo y provocar fallos. Desaparece con hardware real.</summary>
public sealed partial class SimulatorViewModel : ObservableObject
{
    private readonly ControlService _service;
    private bool _syncing;

    private SimulatedHardware Simulation => _service.Simulation!;

    public SimulatorViewModel(ControlService service)
    {
        _service = service;
        Machines =
        [
            new(SimulatedMachine.Desktop, Texts.Get("sim.desktop")), new(SimulatedMachine.Laptop, Texts.Get("sim.laptop")),
            new(SimulatedMachine.ModesLaptop, Texts.Get("sim.modes")), new(SimulatedMachine.UntestedModesLaptop, Texts.Get("sim.modes.untested")),
            new(SimulatedMachine.LockedLaptop, Texts.Get("sim.locked")), new(SimulatedMachine.WorstCase, Texts.Get("sim.worst")),
            new(SimulatedMachine.Empty, Texts.Get("sim.empty")),
        ];
        Faults = [.. new[] { "none", "hot", "sensor", "fan", "write" }.Select(f => new Choice<string>(f, Texts.Get("sim.fault." + f)))];
        _syncing = true;
        Machine = Machines.First(m => m.Value == service.Scenario);
        Fault = Faults[0];
        Load = Simulation.Load;
        _syncing = false;
    }

    public IReadOnlyList<Choice<SimulatedMachine>> Machines { get; }
    public IReadOnlyList<Choice<string>> Faults { get; }

    [ObservableProperty] public partial Choice<SimulatedMachine> Machine { get; set; }
    [ObservableProperty] public partial Choice<string> Fault { get; set; }
    [ObservableProperty] public partial double Load { get; set; }

    /// <summary>Al cambiar de equipo, el simulador empieza de cero.</summary>
    public void Sync()
    {
        _syncing = true;
        if (Machine.Value != _service.Scenario) Machine = Machines.First(m => m.Value == _service.Scenario);
        _syncing = false;
    }

    partial void OnMachineChanged(Choice<SimulatedMachine> value)
    {
        if (_syncing || value is null) return;
        _service.SwitchMachine(value.Value);
        _syncing = true;
        (Fault, Load) = (Faults[0], Simulation.Load);
        _syncing = false;
    }

    partial void OnLoadChanged(double value)
    {
        if (!_syncing) Simulation.Load = value;
    }

    partial void OnFaultChanged(Choice<string> value)
    {
        if (_syncing || value is null) return;
        var hardware = Simulation;
        string[] processor = ["cpu.package", "cpu.core1", "cpu.core2"];
        foreach (var id in processor) hardware.RepairSensor(id);
        foreach (var fan in hardware.Fans) hardware.BlockFan(fan.Id, false);
        hardware.FailWrites = false;

        switch (value.Value)
        {
            case "hot": hardware.SetSensor("cpu.package", 96); break;
            case "sensor": foreach (var id in processor) hardware.RemoveSensor(id); break;
            case "fan" when hardware.Fans.Count > 0: hardware.BlockFan(hardware.Fans[0].Id); break;
            case "write": hardware.FailWrites = true; break;
        }
    }
}
