using Autodesk.Revit.UI;
using BimContour.Revit.StubCode.ViewModels;
using BimContour.Revit.StubCode.Views;

namespace BimContour.Revit.StubCode;

/// <summary>
///     Orchestrates the plugin command: binds the view model to the active document and shows the
///     tabbed window modelessly.
/// </summary>
public sealed class StubCodeManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private static bool _windowShown;

    public StubCodeManager(MainViewModel viewModel, MainView view)
    {
        _viewModel = viewModel;
        _view = view;

        // Bind the view to this exact view model: the container resolves the singletons, so the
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

        Host.GetService<StubCodeManager>()._view.PersistGeometry();
    }
}
