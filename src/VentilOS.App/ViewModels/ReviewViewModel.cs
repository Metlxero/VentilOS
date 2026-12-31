using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core.Ipc;
using VentilOS.Core.Machine;

namespace VentilOS.App.ViewModels;

/// <summary>Antes de dar permiso en una laptop: qué se va a escribir, de dónde salió y cómo se deshace.</summary>
public sealed partial class ReviewViewModel(ControlService service) : ObservableObject
{
    private readonly ControlMethod _method = service.Method!;

    public string Machine => Wording.MachineName(service.Machine);
    public string Source => Texts.Format("review.source", _method.Source, _method.Author);
    public string Body => Texts.Get(service.UsesModes ? "review.body.modes" : "review.body");
    public string Undo => Texts.Get(service.UsesModes ? "review.undo.modes" : "review.undo");
    public string Risk => Texts.Get(service.Support switch
    {
        { Reason: SupportReason.VendorMethod } => "review.risk.modes",
        { Reason: SupportReason.VendorMethodUntested } => "review.risk.modes.untested",
        { Profile.Trust: ProfileTrust.Verified } => "review.risk.tested",
        _ => "review.risk",
    });
    public IReadOnlyList<WriteStep> Writes => _method.Writes;

    [RelayCommand] private void Accept() => service.CompleteSetup(allow: true);
    [RelayCommand] private void Back() => service.CancelReview();
}
