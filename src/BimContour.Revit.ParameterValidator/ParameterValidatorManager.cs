using System;
using Autodesk.Revit.UI;
using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Core.Serialization;
using BimContour.Revit.ParameterValidator.Services;
using BimContour.Revit.ParameterValidator.ViewModels;
using BimContour.Revit.ParameterValidator.Views;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ParameterValidator;

/// <summary>
///     Orchestrates the plugin command: binds the view model to the active document, shows the
///     tabbed window modelessly and flushes the per-document settings when the window hides or the
///     session ends.
/// </summary>
public sealed class ParameterValidatorManager
{
    private static readonly ValidationSettingsSerializer SettingsSerializer = new();

    private readonly MainViewModel _viewModel;
    private readonly MainView _view;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<ParameterValidatorManager> _logger;
    private static bool _windowShown;

    public ParameterValidatorManager(
        MainViewModel viewModel,
        MainView view,
        RevitTaskExecutor revit,
        ILogger<ParameterValidatorManager> logger)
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

        var manager = Host.TryGetService<ParameterValidatorManager>();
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
        var settings = _viewModel.SettingsTab.BuildSettings();
        if (uiApplication is null || settings is null) return;

        // Captured on the UI thread: the posted action runs later, when the document may differ.
        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        // The settings belong to the document the window was opened on; after a document switch
        // they must not be written into the newly active one.
        var settingsDocumentKey = _viewModel.SettingsTab.DocumentKey;
        var documentKey = DocumentKey(document);
        if (settingsDocumentKey is not null
            && !string.Equals(settingsDocumentKey, documentKey, StringComparison.Ordinal)) return;

        _revit.Post(() => SaveSettings(uiApplication, documentKey, settings));
    }

    private void SaveSettings(UIApplication uiApplication, string documentKey, ValidationSettings settings)
    {
        try
        {
            var document = uiApplication.ActiveUIDocument?.Document;

            // The user may have switched documents while the flush was queued.
            if (document is null || DocumentKey(document) != documentKey) return;

            var store = new ValidationSettingsStore(document);

            // A hide with nothing changed must not open a transaction and dirty the document.
            if (store.Load() is { } stored && SettingsEqual(stored, settings)) return;

            using var transaction = new Autodesk.Revit.DB.Transaction(document, "ParameterValidator: Save settings");
            transaction.Start();
            store.Save(settings);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ParameterValidator: не удалось сохранить настройки в документ.");
        }
    }

    private static bool SettingsEqual(ValidationSettings left, ValidationSettings right)
        => string.Equals(
            SettingsSerializer.Serialize(left),
            SettingsSerializer.Serialize(right),
            StringComparison.Ordinal);

    /// <summary>
    ///     The document's identity for the deferred save: the full path, or the title for a document
    ///     that has never been saved.
    /// </summary>
    private static string DocumentKey(Autodesk.Revit.DB.Document document) =>
        document.PathName.Length > 0 ? document.PathName : document.Title;
}
