namespace VentilOS.Core.Automation;

public enum RuleKind { Program, Battery, Hours }

/// <summary>Cuándo usar un perfil sin que la persona lo pida.</summary>
/// <param name="Program">Nombre del proceso, sin ".exe".</param>
public sealed record ProfileRule(string Id, RuleKind Kind, string ProfileId, string? Program = null, TimeOnly? From = null, TimeOnly? To = null);

/// <param name="OnBattery">Null si el equipo no tiene batería.</param>
public sealed record Surroundings(IReadOnlySet<string> Programs, bool? OnBattery, TimeOnly Now);

/// <summary>Elige el perfil según lo que pasa en la computadora y devuelve el anterior al terminar.</summary>
public sealed class ProfileRules
{
    private string? _rule;
    private string? _previous;
    private string? _applied;

    /// <summary>Gana un programa abierto, luego la batería y al final el horario.</summary>
    public static ProfileRule? Match(IReadOnlyList<ProfileRule> rules, Surroundings now) => rules.Where(r => r.Kind switch
    {
        RuleKind.Program => r.Program is { Length: > 0 } name && now.Programs.Contains(name),
        RuleKind.Battery => now.OnBattery == true,
        // Un horario puede cruzar la medianoche.
        _ => r is { From: { } from, To: { } to } && from != to && now.Now.IsBetween(from, to),
    }).OrderBy(r => r.Kind).FirstOrDefault();

    /// <returns>Perfil que hay que poner, o null si no cambia nada.</returns>
    public string? Update(IReadOnlyList<ProfileRule> rules, Surroundings now, string active)
    {
        var match = Match(rules, now);
        // La persona eligió otro perfil mientras tanto: su decisión vale hasta que cambie la situación.
        var overridden = _applied is not null && active != _applied;
        if (match?.Id == _rule) return null;
        _rule = match?.Id;
        if (match is null)
        {
            var back = overridden || _previous == active ? null : _previous;
            (_previous, _applied) = (null, null);
            return back;
        }

        if (_applied is null || overridden) _previous = active;
        _applied = match.ProfileId;
        return match.ProfileId == active ? null : match.ProfileId;
    }

    /// <returns>Perfil que hay que devolver al cerrar el programa.</returns>
    public string? Stop(string active) => _applied is not null && active == _applied && _previous != active ? _previous : null;
}
