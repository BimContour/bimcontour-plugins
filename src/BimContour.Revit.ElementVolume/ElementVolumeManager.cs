using Autodesk.Revit.UI;
using BimContour.Revit.ElementVolume.ViewModels;
using BimContour.Revit.ElementVolume.Views;

namespace BimContour.Revit.ElementVolume;

/// <summary>
///     Orchestrates the plugin command: binds the view model to the active document and shows the
///     tabbed window modelessly.
/// </summary>
public sealed class ElementVolumeManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private static bool _windowShown;

    public ElementVolumeManager(MainViewModel viewModel, MainView view)
    {
        _viewModel = viewModel;
        _view = view;

        // Привязываем представление к этому же экземпляру VM: контейнер отдаёт синглтоны, поэтому
        // представление не должно создавать второй.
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

        Host.GetService<ElementVolumeManager>()._view.PersistGeometry();
    }
}
