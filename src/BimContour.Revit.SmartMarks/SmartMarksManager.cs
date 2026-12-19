using Autodesk.Revit.UI;
using BimContour.Revit.SmartMarks.ViewModels;
using BimContour.Revit.SmartMarks.Views;

namespace BimContour.Revit.SmartMarks;

/// <summary>
///     Orchestrates the plugin command: binds the view model to the active document and shows the tabbed
///     window modelessly.
/// </summary>
public sealed class SmartMarksManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private static bool _windowShown;

    /// <summary>Creates the manager.</summary>
    public SmartMarksManager(MainViewModel viewModel, MainView view)
    {
        _viewModel = viewModel;
        _view = view;
        _view.DataContext = viewModel;
    }

    /// <summary>Shows the window owned by Revit.</summary>
    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
    }

    /// <summary>
    ///     Saves the window geometry into the plugin settings when the window was shown at least once.
    ///     No-op otherwise, so a window that was never opened cannot overwrite stored geometry with its
    ///     XAML defaults. Called by the plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for
    ///     plugin windows when Revit exits.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        Host.GetService<SmartMarksManager>()._view.PersistGeometry();
    }
}
