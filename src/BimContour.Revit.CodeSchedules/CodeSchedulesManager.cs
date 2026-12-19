using Autodesk.Revit.UI;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.CodeSchedules.Views;

namespace BimContour.Revit.CodeSchedules;

/// <summary>
///     Orchestrates the plugin command: binds the view models to the active document and shows the
///     tabbed window modelessly.
/// </summary>
public sealed class CodeSchedulesManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private static bool _windowShown;

    public CodeSchedulesManager(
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
    ///     Stops the plugin's Revit event subscriptions. Called from the plugin's <c>OnShutdown</c>:
    ///     the document-change watcher must not keep firing into a module that Revit is tearing down.
    /// </summary>
    public void Detach() => _viewModel.Detach();

    /// <summary>
    ///     Saves the window geometry into the plugin settings when the window was shown at least once.
    ///     No-op otherwise, so a window that was never opened cannot overwrite stored geometry with
    ///     its XAML defaults. Called by the plugin's <c>OnShutdown</c>: WPF does not raise
    ///     <c>Closing</c> for plugin windows when Revit exits, so a session closed without hiding the
    ///     window would silently drop the persisted geometry. The same call detaches the document
    ///     event subscriptions, and only when the manager was actually used — resolving it on
    ///     shutdown would build the window for nothing.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        var manager = Host.GetService<CodeSchedulesManager>();
        manager.Detach();
        manager._view.PersistGeometry();
    }
}
