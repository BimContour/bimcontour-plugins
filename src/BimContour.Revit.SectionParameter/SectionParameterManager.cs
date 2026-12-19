using System;
using Autodesk.Revit.UI;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Services;
using BimContour.Revit.SectionParameter.ViewModels;
using BimContour.Revit.SectionParameter.Views;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter;

/// <summary>
///     Orchestrates the plugin command: binds the view model to the active document, shows the
///     tabbed window modelessly and flushes the per-document settings when the window hides or the
///     session ends.
/// </summary>
public sealed class SectionParameterManager
{
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<SectionParameterManager> _logger;
    private static bool _windowShown;

    public SectionParameterManager(
        MainViewModel viewModel,
        MainView view,
        RevitTaskExecutor revit,
        ILogger<SectionParameterManager> logger)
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

        // Building forms happens entirely in Revit's in-place editor: the form table is refreshed
        // when the user returns to the window, so new forms and renames show up.
        _view.Activated += (_, _) => _viewModel.SetupTab.RefreshForms();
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

        var manager = Host.TryGetService<SectionParameterManager>();
        manager?._view.PersistGeometry();
        manager?.FlushSettingsIfShown();
    }

    /// <summary>
    ///     Persists the «Настройка» tab's live state into the active document's Extensible Storage,
    ///     on the Revit thread. Best-effort: at shutdown the external event may never run, and the
    ///     flush already happened when the window hid.
    /// </summary>
    public void FlushSettingsIfShown()
    {
        if (!_windowShown) return;

        var uiApplication = _viewModel.AttachedUiApplication;
        var settings = _viewModel.SetupTab.BuildSettings();
        if (uiApplication is null || settings is null) return;

        // Captured on the UI thread: the posted action runs later, when the document may differ.
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        var documentKey = DocumentKey(document);
        _revit.Post(() => SaveSettings(uiApplication, documentKey, settings));
    }

    private void SaveSettings(UIApplication uiApplication, string documentKey, SectionParameterSettings settings)
    {
        try
        {
            var document = uiApplication.ActiveUIDocument?.Document;

            // The user may have switched documents while the flush was queued.
            if (document is null || DocumentKey(document) != documentKey) return;

            using var transaction = new Autodesk.Revit.DB.Transaction(document, "SectionParameter: Save settings");
            transaction.Start();
            new SectionSettingsStore(document).Save(settings);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SectionParameter: не удалось сохранить настройки в документ.");
        }
    }

    /// <summary>
    ///     The document's identity for the deferred save: the full path, or the title for a document
    ///     that has never been saved.
    /// </summary>
    private static string DocumentKey(Autodesk.Revit.DB.Document document) =>
        document.PathName.Length > 0 ? document.PathName : document.Title;
}
