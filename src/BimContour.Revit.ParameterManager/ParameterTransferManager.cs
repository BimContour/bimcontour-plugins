using Autodesk.Revit.UI;
using BimContour.Revit.ParameterManager.ViewModels;
using BimContour.Revit.ParameterManager.Views;

namespace BimContour.Revit.ParameterManager;

/// <summary>
///     Orchestrates the plugin command: binds the view models to the active document and shows the
///     tabbed window modelessly.
/// </summary>
public sealed class ParameterTransferManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private static bool _windowShown;

    public ParameterTransferManager(
        MainViewModel viewModel,
        MainView view)
    {
        _viewModel = viewModel;
        _view = view;

        // Bind the view to its exact view model; the container resolves the singletons, so the
        // view must not resolve its own second instance.
        _view.DataContext = viewModel;
    }

    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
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

        Host.GetService<ParameterTransferManager>()._view.PersistGeometry();
    }
}
