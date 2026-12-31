using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using VentilOS.App.Services;
using VentilOS.Core.Ipc;

namespace VentilOS.App.ViewModels;

/// <summary>Antes de dar permiso en una laptop: qué se va a escribir, de dónde salió y cómo se deshace.</summary>
public sealed partial class ReviewViewModel(ControlService service) : ObservableObject
{
    private readonly ControlMethod _method = service.Method!;

    public string Machine => Wording.MachineName(service.Machine);
    public string Source => Texts.Format("review.source", _method.Source, _method.Author);
    public IReadOnlyList<WriteStep> Writes => _method.Writes;

    [RelayCommand] private void Accept() => service.CompleteSetup(allow: true);
    [RelayCommand] private void Back() => service.CancelReview();
}
