using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.ViewModels;
using BimContour.Revit.ModelComparer.Views;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer;

/// <summary>
///     Orchestrates the plugin command: binds the singleton window to the live application, shows it
///     modelessly and flushes the settings when the window hides or the session ends.
/// </summary>
public sealed class ModelComparerManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<ModelComparerManager> _logger;
    private static bool _windowShown;

    /// <summary>Creates the manager with its UI dependencies.</summary>
    /// <param name="viewModel">The window's main view model.</param>
    /// <param name="view">The plugin window.</param>
    /// <param name="store">The plugin settings store.</param>
    /// <param name="logger">The plugin log.</param>
    public ModelComparerManager(
        MainViewModel viewModel,
        MainView view,
        JsonSettingsStore<AppSettings> store,
        ILogger<ModelComparerManager> logger)
    {
        _viewModel = viewModel;
        _view = view;
        _store = store;
        _logger = logger;

        // Bind the view to this exact view model: the container resolves singletons, so letting the
        // window resolve its own view model would produce a second, empty instance.
        _view.DataContext = viewModel;

        // The hide keeps the singleton window alive; settings must not wait for the shutdown.
        _view.Closing += (_, _) => SaveSettings();
    }

    /// <summary>Runs the command and shows the window modelessly.</summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
        _logger.LogInformation("ModelComparer window shown.");
    }

    /// <summary>
    ///     Saves the window geometry when the window was shown at least once. Called by the plugin's
    ///     <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for plugin windows when Revit exits.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        var manager = Host.TryGetService<ModelComparerManager>();
        manager?._view.PersistGeometry();
        manager?.SaveSettings();
    }

    private void SaveSettings()
    {
        try
        {
            _store.Save(_viewModel.CollectSettings());
        }
        catch (Exception exception)
        {
            // A failed settings save must never break the hide or the shutdown.
            _logger.LogWarning(exception, "ModelComparer: не удалось сохранить настройки.");
        }
    }
}
