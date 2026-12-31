using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using VentilOS.Core.Control;
using VentilOS.Core.Ipc;

namespace VentilOS.Cli;

/// <summary>Órdenes de la consola. Usa el mismo canal que la aplicación, con los mismos límites.</summary>
public static class Commands
{
    private const string Help = """
        ventilos estado            temperaturas y ventiladores
        ventilos estado --json     lo mismo, para otros programas
        ventilos equipo            modelo y compatibilidad
        ventilos perfil <nombre>   automatico, silencio, normal, fuerte o maximo
        """;

    private static readonly Dictionary<string, string> Profiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["automatico"] = BuiltInProfiles.AutomaticId, ["automático"] = BuiltInProfiles.AutomaticId, ["silencio"] = BuiltInProfiles.SilentId,
        ["normal"] = BuiltInProfiles.BalancedId, ["fuerte"] = BuiltInProfiles.GamingId, ["maximo"] = BuiltInProfiles.MaximumId, ["máximo"] = BuiltInProfiles.MaximumId,
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static async Task<int> RunAsync(string[] args, FeedClient client, TextWriter output, TextWriter error, TimeSpan? patience = null)
    {
        if (args is not (["estado"] or ["estado", "--json"] or ["equipo"] or ["perfil", _]))
        {
            await output.WriteLineAsync(Help);
            return args is [] or ["ayuda"] or ["--help"] ? 0 : 1;
        }

        string? profileId = null;
        if (args is ["perfil", var name] && !Profiles.TryGetValue(name, out profileId))
        {
            await error.WriteLineAsync($"No existe el perfil \"{name}\".");
            return 1;
        }

        // La primera lectura del equipo puede tardar.
        var limit = DateTime.UtcNow + (patience ?? TimeSpan.FromSeconds(30));
        if (!await Until(() => client.State is { Report: not null, Control: not null }, limit))
        {
            await error.WriteLineAsync(client.State.Status == FeedStatus.Incompatible
                ? "El servicio es de otra versión." : "El servicio no responde. Ábrelo desde el programa con el botón Activar.");
            return 2;
        }

        var (report, control) = (client.State.Report!, client.State.Control!);
        if (profileId is not null) return await Use(profileId, client, report, control, output, error, limit);
        if (args[0] == "equipo")
        {
            await output.WriteLineAsync($"{report.Machine.Manufacturer} {report.Machine.Model}\n{report.Support.Level} ({report.Support.Reason})\nPawnIO: {(report.DriverInstalled ? "sí" : "no")}");
            return 0;
        }

        var sensors = control.Engine.Sensors.Select(s => new { s.Sensor.Name, Kind = s.Sensor.Kind.ToString(), s.Value, Health = s.Health.ToString() });
        var fans = control.Engine.Fans.Select(f => new { f.Fan.Name, f.Rpm, f.Percent, State = f.State.ToString(), Mode = f.Mode?.ToString() });
        if (args.Length == 2)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(new { Profile = control.Plan.Profile.Id, Sensors = sensors, Fans = fans }, Json));
            return 0;
        }

        static string Number(double? value) => value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "sin dato";
        foreach (var sensor in sensors) await output.WriteLineAsync($"{sensor.Name}: {Number(sensor.Value)}");
        foreach (var fan in fans) await output.WriteLineAsync($"{fan.Name}: {(fan.Mode is null ? $"{Number(fan.Rpm)} RPM, {Number(fan.Percent)} %" : $"modo {fan.Mode}, {Number(fan.Rpm)} RPM")}");
        return 0;
    }

    private static async Task<int> Use(string id, FeedClient client, HardwareReport report, ControlState control, TextWriter output, TextWriter error, DateTime limit)
    {
        // El permiso se da en la aplicación, donde se explica qué se va a cambiar.
        if (control.Plan.ControlledFans.Count == 0)
        {
            await error.WriteLineAsync("Primero permite el control desde el programa.");
            return 3;
        }

        var profile = id == BuiltInProfiles.AutomaticId ? BuiltInProfiles.Automatic
            : BuiltInProfiles.Create(report.Sensors, [.. control.Engine.Fans.Select(f => f.Fan)]).FirstOrDefault(p => p.Id == id);
        if (profile is null)
        {
            await error.WriteLineAsync("Esta laptop solo tiene automático, silencio y fuerte.");
            return 3;
        }

        if (id != BuiltInProfiles.AutomaticId && control.Engine.Fans.Any(f => f.Fan is { HasModes: true, NeedsTest: true }
                && control.Plan.Setups.GetValueOrDefault(f.Fan.Id) is not { IsTested: true }))
        {
            await error.WriteLineAsync("Primero prueba un modo desde el programa y consérvalo.");
            return 3;
        }

        var number = client.Send(new SetPlan(control.Plan with { Profile = profile }));
        if (number is null || !await Until(() => client.State.Reply?.Number >= number, limit))
        {
            await error.WriteLineAsync("El servicio no respondió.");
            return 2;
        }

        if (client.State.Reply!.Result == CommandResult.Accepted)
        {
            await output.WriteLineAsync("Listo.");
            return 0;
        }

        await error.WriteLineAsync($"El servicio no lo aceptó: {client.State.Reply.Result}.");
        return 3;
    }

    private static async Task<bool> Until(Func<bool> condition, DateTime limit)
    {
        while (!condition())
        {
            if (DateTime.UtcNow > limit) return false;
            await Task.Delay(50);
        }

        return true;
    }
}
