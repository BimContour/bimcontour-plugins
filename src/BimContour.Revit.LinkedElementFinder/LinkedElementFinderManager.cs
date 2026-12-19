using System;
using Autodesk.Revit.UI;
using BimContour.Revit.LinkedElementFinder.ViewModels;
using BimContour.Revit.LinkedElementFinder.Views;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder;

/// <summary>
///     Orchestrates the plugin command: binds the singleton window to the active document, shows it
///     modelessly and flushes the settings when the window hides or the session ends.
/// </summary>
public sealed class LinkedElementFinderManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<LinkedElementFinderManager> _logger;
    private static bool _windowShown;

    /// <summary>Creates the manager with its UI dependencies.</summary>
    public LinkedElementFinderManager(
        MainViewModel viewModel,
        MainView view,
        JsonSettingsStore<AppSettings> store,
        ILogger<LinkedElementFinderManager> logger)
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
    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
    }

    /// <summary>
    ///     Saves the window geometry and the search state when the window was shown at least once.
    ///     Called by the plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for plugin
    ///     windows when Revit exits.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        var manager = Host.TryGetService<LinkedElementFinderManager>();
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
            _logger.LogWarning(exception, "LinkedElementFinder: не удалось сохранить настройки.");
        }
    }
}
