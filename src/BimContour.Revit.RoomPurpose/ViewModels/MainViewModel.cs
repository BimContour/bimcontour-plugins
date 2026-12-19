using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.RoomPurpose.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the three tab view models and the
///     shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>The tab index of the «Назначение» tab in <see cref="MainView" />'s tab control.</summary>
    private const int AssignTabIndex = 1;

    private readonly DocumentIdentityTracker _resultsDocument = new();
    private readonly ILogger<MainViewModel> _logger;

    /// <summary>The document the «Настройка» tab is bound to; <see langword="null" /> when the window was opened without a document.</summary>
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
        AssignTabViewModel assignTab,
        ResultsTabViewModel resultsTab,
        InstructionManager instruction,
        ILogger<MainViewModel> logger)
        : base(instruction)
    {
        SetupTab = setupTab;
        AssignTab = assignTab;
        ResultsTab = resultsTab;
        _logger = logger;

        // A run produces rows for its source document; the tracker must follow, so the next window
        // open does not mistake those rows for another document's and reset them.
        SetupTab.FillCompleted += () => _resultsDocument.Remember(ResultsTab.SourceDocumentKey);
        AssignTab.AssignmentCompleted += () => _resultsDocument.Remember(ResultsTab.SourceDocumentKey);
    }

    public SetupTabViewModel SetupTab { get; }

    public AssignTabViewModel AssignTab { get; }

    public ResultsTabViewModel ResultsTab { get; }

    /// <summary>
    ///     Rebuilds the «Назначение» conditions when its tab becomes active, so the list always mirrors
    ///     the live rules of the «Настройка» tab.
    /// </summary>
    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == AssignTabIndex) AssignTab.RefreshConditions();
    }

    /// <summary>
    ///     The document the «Настройка» tab's live state belongs to; the flush writes only there —
    ///     never into whichever document happens to be active when the window hides.
    /// </summary>
    public Document? AttachedDocument => _attachedDocument;

    /// <summary>
    ///     Binds the tab view models to the active document. Runs inside the command's API context:
    ///     the previous document's settings are flushed first, so a document switch cannot lose the
    ///     configured state.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        var document = uiApplication.ActiveUIDocument?.Document;
        var documentKey = DocumentIdentity.Key(document);

        // The selection command needs the current UI application; the rows themselves survive an
        // ordinary reopen and are cleared only when the document actually changes below.
        ResultsTab.Attach(uiApplication);

        // The previous document's identity was captured as a key in its own context: its wrapper
        // cannot be dereferenced here (see the API-context gotcha in AGENTS.md).
        var documentChanged = _attachedDocumentKey is not null && documentKey is not null
            && !string.Equals(_attachedDocumentKey, documentKey, StringComparison.Ordinal);

        if (documentChanged)
            FlushSettings(_attachedDocument!);

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared filters, while reopening the window keeps the last run visible.
        if (_resultsDocument.HasChanged(document))
            ResultsTab.Reset();

        // The setup tab is bound to one document: rebind it only on an actual document change (or
        // the first open). An ordinary reopen must keep the unsaved edits of the rules table —
        // rereading the stored settings would silently drop them.
        if (documentChanged || _attachedDocument is null)
        {
            SetupTab.Initialize(uiApplication);
            AssignTab.Initialize(uiApplication);
        }

        _attachedDocument = document;
        _attachedDocumentKey = documentKey;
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

            using var transaction = new Transaction(document, "RoomPurpose: Save settings");
            transaction.Start();
            new RoomSettingsStore(document).Save(settings);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "RoomPurpose: не удалось сохранить настройки при смене документа.");
        }
    }
}
