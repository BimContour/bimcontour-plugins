using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.SectionParameter.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the three tab view models and the
///     shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>The index of the «Виды проверки» tab; entering it refreshes the table.</summary>
    public const int CheckViewsTabIndex = 2;

    private readonly DocumentIdentityTracker _resultsDocument = new();
    private readonly ILogger<MainViewModel> _logger;
    private Document? _attachedDocument;

    /// <summary>
    ///     The <see cref="DocumentIdentity.Key"/> of <see cref="_attachedDocument"/>, computed in the
    ///     command context that bound the window. The document's managed wrapper is not stable
    ///     across API contexts, so document changes are detected by comparing pre-computed keys.
    /// </summary>
    private string? _attachedDocumentKey;

    [ObservableProperty] private int _selectedTabIndex;

    public MainViewModel(
        SetupTabViewModel setupTab,
        CheckViewsTabViewModel checkViewsTab,
        ResultsTabViewModel resultsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        SetupTab = setupTab;
        CheckViewsTab = checkViewsTab;
        ResultsTab = resultsTab;
        _logger = logger;
    }

    public SetupTabViewModel SetupTab { get; }

    public CheckViewsTabViewModel CheckViewsTab { get; }

    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>The UI application of the last window open, for the settings flush.</summary>
    public UIApplication? AttachedUiApplication { get; private set; }

    /// <summary>
    ///     Binds the tab view models to the active document. Runs inside the command's API context:
    ///     the previous document's settings are flushed first, so a document switch cannot lose the
    ///     configured state.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        AttachedUiApplication = uiApplication;
        var document = uiApplication.ActiveUIDocument?.Document;
        var documentKey = DocumentIdentity.Key(document);

        // The selection command needs the current UI application; the rows themselves survive an
        // ordinary reopen and are cleared only when the document actually changes below.
        ResultsTab.Attach(uiApplication);

        // The previous document's identity was captured as a key in its own context: its wrapper
        // cannot be dereferenced here (see the API-context gotcha in AGENTS.md).
        if (_attachedDocumentKey is not null && documentKey is not null
            && !string.Equals(_attachedDocumentKey, documentKey, StringComparison.Ordinal))
        {
            // The key is only remembered together with its document.
            FlushSettings(_attachedDocument!);
        }

        _attachedDocument = document;
        _attachedDocumentKey = documentKey;

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared filters, while reopening the window keeps the last run visible.
        if (_resultsDocument.HasChanged(document))
            ResultsTab.Reset();

        SetupTab.Initialize(uiApplication);
        CheckViewsTab.Attach(uiApplication);

        // The tab-change event only fires on switching; a window reopened on this tab refreshes
        // the table explicitly.
        if (SelectedTabIndex == CheckViewsTabIndex) CheckViewsTab.RefreshFromSetupTab();
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == CheckViewsTabIndex) CheckViewsTab.RefreshFromSetupTab();
    }

    /// <summary>
    ///     Persists the tab's live state into the outgoing document on a document switch. Best
    ///     effort — a centrally owned or read-only document keeps the settings only until Revit's
    ///     own save.
    /// </summary>
    private void FlushSettings(Document document)
    {
        try
        {
            var settings = SetupTab.BuildSettings();

            using var transaction = new Transaction(document, "SectionParameter: Save settings");
            transaction.Start();
            new SectionSettingsStore(document).Save(settings);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "SectionParameter: не удалось сохранить настройки при смене документа.");
        }
    }
}
