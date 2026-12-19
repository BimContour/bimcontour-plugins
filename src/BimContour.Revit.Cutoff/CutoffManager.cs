using Autodesk.Revit.UI;
using BimContour.Revit.Cutoff.ViewModels;
using BimContour.Revit.Cutoff.Views;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Cutoff;

/// <summary>
///     Orchestrates the plugin command: binds the window to the active document and shows it
///     modelessly. All model work happens on the Revit thread through <see cref="Ui.Services.RevitTaskExecutor" />
///     from the window view model.
/// </summary>
public sealed class CutoffManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private readonly ILogger<CutoffManager> _logger;
    private static MainView? _shownView;

    /// <summary>Creates the manager with its UI dependencies.</summary>
    public CutoffManager(MainViewModel viewModel, MainView view, ILogger<CutoffManager> logger)
    {
        _viewModel = viewModel;
        _view = view;
        _logger = logger;

        // Bind the view to this exact view model. The container resolves transients as new
        // instances, so letting the view resolve its own view model would produce a second,
        // empty instance.
        _view.DataContext = viewModel;
    }

    /// <summary>Runs the command and shows the window modelessly.</summary>
    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _shownView = _view;
        _logger.LogInformation("Cutoff window shown.");
    }

    /// <summary>
    ///     Saves the window geometry into the plugin settings when the window was shown at least once.
    ///     Called by the plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for plugin
    ///     windows when Revit exits, so a session closed without hiding the window would silently
    ///     drop the persisted geometry.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (_shownView is { WasShown: true }) _shownView.PersistGeometry();
    }
}
