using Autodesk.Revit.UI;
using BimContour.Revit.ModelInitializator.ViewModels;
using BimContour.Revit.ModelInitializator.Views;

namespace BimContour.Revit.ModelInitializator;

/// <summary>
///     Orchestrates the initializer command: binds the view models to the active document and shows the window.
/// </summary>
public sealed class ModelInitializatorManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private static bool _windowShown;

    /// <summary>
    ///     Creates the manager with its UI dependencies.
    /// </summary>
    public ModelInitializatorManager(MainViewModel viewModel, MainView view)
    {
        _viewModel = viewModel;
        _view = view;

        // Bind the view to this exact view model. The view is a singleton, so assigning the
        // data context here keeps it wired to the single shared view model.
        _view.DataContext = viewModel;
    }

    /// <summary>
    ///     Runs the command against the active document and shows the initializer window modelessly.
    /// </summary>
    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication.ActiveUIDocument.Document);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
    }

    /// <summary>
    ///     Saves the window geometry into the plugin settings when the window was shown at least once.
    ///     No-op otherwise, so a window that was never opened cannot overwrite stored geometry with
    ///     its XAML defaults. Called by the plugin's <c>OnShutdown</c>: WPF does not raise
    ///     <c>Closing</c> for plugin windows when Revit exits, so a session closed without hiding the
    ///     window would silently drop the persisted geometry.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        Host.GetService<ModelInitializatorManager>()._view.PersistGeometry();
    }
}
