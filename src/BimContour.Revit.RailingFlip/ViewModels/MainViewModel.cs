using Autodesk.Revit.UI;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.RailingFlip.ViewModels;

/// <summary>
///     The data and commands of the plugin window: the «Ограждения» tab view model and the shared
///     instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>Creates the window view model.</summary>
    public MainViewModel(RailingTabViewModel railing, InstructionManager instruction)
        : base(instruction)
    {
        Railing = railing;
    }

    /// <summary>The «Ограждения» tab.</summary>
    public RailingTabViewModel Railing { get; }

    /// <summary>
    ///     Binds the tab to the active document and reads the current selection. Called on the Revit
    ///     thread by the ribbon command, so the first read needs no external event.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        Railing.Attach(uiApplication);

        // A previous read/turn may still be queued: it owns the table until it finishes, and the
        // window is shown with its result. A missed recapture is one click away.
        if (!Railing.IsBusy) Railing.CaptureSelection();
    }

    /// <summary>Called by the window on activation to drop rows that belong to another document.</summary>
    public void OnWindowActivated() => Railing.OnWindowActivated();
}
