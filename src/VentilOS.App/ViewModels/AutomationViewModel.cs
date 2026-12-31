using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core.Automation;
using VentilOS.Core.Control;

namespace VentilOS.App.ViewModels;

public sealed record RuleRow(string Id, string Text);

public sealed partial class PluginRow(Companion companion, Plugin plugin, bool allowed) : ObservableObject
{
    public string Name => plugin.Name;
    public string Description => plugin.Description;
    [ObservableProperty] public partial bool IsAllowed { get; set; } = allowed;
    partial void OnIsAllowedChanged(bool value) => companion.AllowPlugin(plugin, value);
}

/// <summary>Cambios automáticos de velocidad y complementos, dentro de Ajustes.</summary>
public sealed partial class AutomationViewModel : ObservableObject
{
    private const int MostRules = 20;
    private readonly ControlService _service;

    public AutomationViewModel(ControlService service, Companion companion)
    {
        _service = service;
        Kinds = [new(RuleKind.Program, Texts.Get("rule.program")), new(RuleKind.Hours, Texts.Get("rule.hours")), new(RuleKind.Battery, Texts.Get("rule.battery"))];
        Kind = Kinds[0];
        string[] ids = [BuiltInProfiles.SilentId, BuiltInProfiles.BalancedId, BuiltInProfiles.GamingId, BuiltInProfiles.MaximumId, BuiltInProfiles.AutomaticId];
        Profiles = [.. ids.Concat(service.CustomProfiles.Select(p => p.Id)).Select(id => new Choice<string>(id, service.ProfileName(id)))];
        Profile = Profiles[0];
        Hours = [.. Enumerable.Range(0, 24).Select(h => new Choice<int>(h, new TimeOnly(h, 0).ToString("t", Texts.Culture)))];
        (From, To) = (Hours[22], Hours[7]);
        Plugins = [.. companion.Plugins.Find().Select(p => new PluginRow(companion, p, service.Config.EnabledPlugins.GetValueOrDefault(p.Id) == p.Hash))];
        Refresh();
    }

    public IReadOnlyList<Choice<RuleKind>> Kinds { get; }
    public IReadOnlyList<Choice<string>> Profiles { get; }
    public IReadOnlyList<Choice<int>> Hours { get; }
    public IReadOnlyList<PluginRow> Plugins { get; }
    public bool HasPlugins => Plugins.Count > 0;
    public bool CanUse => _service.CanControl;

    [ObservableProperty] public partial IReadOnlyList<RuleRow> Rules { get; set; } = [];
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsProgram), nameof(IsHours))] public partial Choice<RuleKind> Kind { get; set; }
    [ObservableProperty] public partial Choice<string> Profile { get; set; }
    [ObservableProperty] public partial Choice<int> From { get; set; }
    [ObservableProperty] public partial Choice<int> To { get; set; }
    [ObservableProperty] public partial string Program { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<string> OpenPrograms { get; set; } = [];
    [ObservableProperty] public partial string? Problem { get; set; }
    public bool IsProgram => Kind.Value == RuleKind.Program;
    public bool IsHours => Kind.Value == RuleKind.Hours;

    /// <summary>Se consultan al abrir el campo, no antes.</summary>
    public void LookForPrograms()
    {
        if (OpenPrograms.Count == 0) OpenPrograms = [.. Desktop.Programs().Order(StringComparer.OrdinalIgnoreCase)];
    }

    [RelayCommand] private void Add()
    {
        var program = Program.Trim();
        if (program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) program = program[..^4];
        Problem = IsProgram && program.Length == 0 ? Texts.Get("rule.noprogram")
            : IsHours && From.Value == To.Value ? Texts.Get("rule.samehour")
            : _service.Config.Rules.Count >= MostRules ? Texts.Get("rule.toomany") : null;
        if (Problem is not null) return;
        var rule = new ProfileRule(Guid.NewGuid().ToString("N"), Kind.Value, Profile.Value, IsProgram ? program : null,
            IsHours ? new TimeOnly(From.Value, 0) : null, IsHours ? new TimeOnly(To.Value, 0) : null);
        _service.Save(_service.Config with { Rules = [.. _service.Config.Rules, rule] });
        Program = "";
        Refresh();
    }

    [RelayCommand] private void Remove(string id)
    {
        _service.Save(_service.Config with { Rules = [.. _service.Config.Rules.Where(r => r.Id != id)] });
        Refresh();
    }

    private void Refresh() => Rules = [.. _service.Config.Rules.Select(r => new RuleRow(r.Id, r.Kind switch
    {
        RuleKind.Program => Texts.Format("rule.program.is", r.Program ?? "", _service.ProfileName(r.ProfileId)),
        RuleKind.Hours => Texts.Format("rule.hours.is", r.From?.ToString("t", Texts.Culture) ?? "", r.To?.ToString("t", Texts.Culture) ?? "", _service.ProfileName(r.ProfileId)),
        _ => Texts.Format("rule.battery.is", _service.ProfileName(r.ProfileId)),
    }))];
}
