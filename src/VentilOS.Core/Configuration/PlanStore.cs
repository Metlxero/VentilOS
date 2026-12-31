using VentilOS.Core.Control;

namespace VentilOS.Core.Configuration;

/// <summary>Plan del servicio. Si el archivo falta o está dañado, todo empieza en automático.</summary>
public sealed class PlanStore(string path)
{
    public ControlPlan Load()
    {
        try
        {
            var plan = ConfigStore.Parse<ControlPlan>(File.ReadAllText(path));
            plan.Check();
            return plan;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return new ControlPlan();
        }
    }

    public void Save(ControlPlan plan) => ConfigStore.WriteSafely(path, ConfigStore.Format(plan));
}
