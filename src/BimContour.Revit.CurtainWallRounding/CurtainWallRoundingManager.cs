using Autodesk.Revit.UI;
using BimContour.Revit.CurtainWallRounding.ViewModels;
using BimContour.Revit.CurtainWallRounding.Views;

namespace BimContour.Revit.CurtainWallRounding;

/// <summary>
///     Orchestrates the plugin command: binds the view model to the active document and shows the
///     window modelessly.
/// </summary>
public sealed class CurtainWallRoundingManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private static bool _windowShown;

    /// <summary>Creates the manager.</summary>
    public CurtainWallRoundingManager(MainViewModel viewModel, MainView view)
    {
        _viewModel = viewModel;
        _view = view;
        _view.DataContext = viewModel;
    }

    /// <summary>Binds the window to the active document and shows it owned by the Revit window.</summary>
    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
    }

    /// <summary>
    ///     Saves the window geometry into the plugin settings when the window was shown at least once.
    ///     Called by the plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for plugin
    ///     windows when Revit exits.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        Host.GetService<CurtainWallRoundingManager>()._view.PersistGeometry();
    }
}
