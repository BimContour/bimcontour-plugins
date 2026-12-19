using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ElementArea.ViewModels;

/// <summary>
///     The data and commands of the plugin window: the «Площадь» tab view model and the shared
///     instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    private readonly DocumentIdentityTracker _areaDocument = new();

    /// <summary>Creates the window view model.</summary>
    public MainViewModel(AreaTabViewModel area, InstructionManager instruction)
        : base(instruction)
    {
        Area = area;
    }

    /// <summary>The «Площадь» tab.</summary>
    public AreaTabViewModel Area { get; }

    /// <summary>
    ///     Binds the tab view model to the active document. The run switch is re-read on every open;
    ///     the results table is cleared when another document becomes active, because its element ids
    ///     mean nothing in the new document.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Initialize(UIApplication uiApplication)
    {
        Area.Attach(uiApplication);

        if (_areaDocument.HasChanged(uiApplication.ActiveUIDocument?.Document)) Area.Reset();
    }
}
