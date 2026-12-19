using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.RoomPurpose.Core.Rules;
using BimContour.Revit.RoomPurpose.Services;
using BimContour.Revit.RoomPurpose.ViewModels;
using BimContour.Revit.RoomPurpose.Views;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose;

/// <summary>
///     Orchestrates the plugin command: binds the view model to the active document, shows the
///     tabbed window modelessly and flushes the per-document settings when the window hides or the
///     session ends.
/// </summary>
public sealed class RoomPurposeManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<RoomPurposeManager> _logger;
    private static bool _windowShown;

    public RoomPurposeManager(
        MainViewModel viewModel,
        MainView view,
        RevitTaskExecutor revit,
        ILogger<RoomPurposeManager> logger)
    {
        _viewModel = viewModel;
        _view = view;
        _revit = revit;
        _logger = logger;

        // Bind the view to this exact view model; the container resolves the singletons, so the
        // view must not resolve its own second instance.
        _view.DataContext = viewModel;

        // The hide keeps the singleton window alive; the settings must not wait for the shutdown.
        _view.Closing += (_, _) => FlushSettingsIfShown();
    }

    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
    }

    /// <summary>
    ///     Saves the window geometry when the window was shown at least once. No-op otherwise, so a
    ///     window that was never opened cannot overwrite stored geometry with its XAML defaults.
    ///     Called by the plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for plugin
    ///     windows when Revit exits.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        var manager = Host.TryGetService<RoomPurposeManager>();
        manager?._view.PersistGeometry();
        manager?.FlushSettingsIfShown();
    }

    /// <summary>
    ///     Persists the «Настройка» tab's live state into the document the tab is bound to, on the
    ///     Revit thread. The flush never targets whichever document happens to be active when the
    ///     window hides: the settings belong to their own document. A window opened without a
    ///     document has nothing to save — its empty state must not wipe a document's stored
    ///     settings. Best-effort: at shutdown the external event may never run, and the flush
    ///     already happened when the window hid.
    /// </summary>
    public void FlushSettingsIfShown()
    {
        if (!_windowShown) return;

        var settings = _viewModel.SetupTab.BuildSettings();
        if (settings is null) return;

        // Captured on the UI thread: the posted action runs later, when the active document may
        // differ — the captured document keeps the save targeted.
        var document = _viewModel.AttachedDocument;
        if (document is null) return;

        _revit.Post(() => SaveSettings(document, settings));
    }

    private void SaveSettings(Document document, PurposeRuleSet settings)
    {
        try
        {
            using var transaction = new Transaction(document, "RoomPurpose: Save settings");
            transaction.Start();
            new RoomSettingsStore(document).Save(settings);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            // A closed document makes the transaction fail here; the state was already flushed on
            // the document switch or when the window hid.
            _logger.LogWarning(exception, "RoomPurpose: не удалось сохранить настройки в документ.");
        }
    }
}
