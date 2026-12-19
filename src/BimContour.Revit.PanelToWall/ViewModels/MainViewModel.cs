using Autodesk.Revit.UI;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.PanelToWall.ViewModels;

/// <summary>
///     The data and commands of the plugin window: the «Витражи» tab view model and the shared
///     instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>Creates the window view model.</summary>
    public MainViewModel(
        PanelToWallTabViewModel tab,
        SettingsTabViewModel settings,
        ResultsTabViewModel results,
        InstructionManager instruction)
        : base(instruction)
    {
        Tab = tab;
        Settings = settings;
        Results = results;
    }

    /// <summary>The «Витражи» tab.</summary>
    public PanelToWallTabViewModel Tab { get; }

    /// <summary>The «Настройки» tab.</summary>
    public SettingsTabViewModel Settings { get; }

    /// <summary>The «Результаты» tab; hidden until the first replacement run.</summary>
    public ResultsTabViewModel Results { get; }

    /// <summary>
    ///     Binds the tab to the active document and reads the current selection. Called on the Revit
    ///     thread by the ribbon command, so the first read needs no external event.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        Tab.Attach(uiApplication);
        Settings.RefreshTypeLists(uiApplication);

        // A previous read/run may still be queued: it owns the table until it finishes, and the
        // window is shown with its result. A missed recapture is one click away.
        if (!Tab.IsBusy) Tab.CaptureSelection();
    }

    /// <summary>Called by the window on activation to drop rows that belong to another document.</summary>
    public void OnWindowActivated() => Tab.OnWindowActivated();
}
