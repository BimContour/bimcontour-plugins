using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;
using BimContour.Revit.LevelParameter.Models;
using BimContour.Revit.LevelParameter.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     The shared logic of the «Планы» and «3D» tabs: one row per included level, a template combo
///     that applies to every created view, and commands that create and open the views. The rows are
///     rebuilt from the «Настройка» tab every time the tab is entered; the selection survives the
///     rebuild. The chosen template and the «apply the level filter» checkbox (shown on «Планы»
///     only) are persisted in the document's settings. A template is required on «Планы»; on «3D»
///     it is optional — without one the view is created like a check view, with the isolation
///     filter only.
/// </summary>
public abstract partial class LevelViewsTabViewModel : StatusViewModelBase
{
    private const string SelectTemplateMessage = "Выберите шаблон вида, чтобы создавать виды.";
    private const string NoSelectionMessage = "Отметьте хотя бы один вид.";

    private readonly RevitTaskExecutor _revit;
    private readonly LevelViewService _service;
    private readonly SetupTabViewModel _setupTab;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<LevelViewsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private UIApplication? _uiApplication;

    /// <summary>Guards the programmatic selection made while the template list is rebuilt.</summary>
    private bool _suppressPersist;

    /// <summary>Whether the user explicitly chose «Без шаблона», so a refresh restores it even when the stored id could not be cleared.</summary>
    private bool _noneChosen;

    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _hasExistingSelection;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private ViewTemplateOption? _selectedTemplate;

    /// <summary>
    ///     Whether the created views receive the level isolation filter. Only the «Планы» tab shows
    ///     the checkbox; the «3D» tab always applies the filter, which is its template-less fallback.
    /// </summary>
    [ObservableProperty] private bool _applyFilter = true;

    protected LevelViewsTabViewModel(
        RevitTaskExecutor revit,
        LevelViewService service,
        SetupTabViewModel setupTab,
        ProgressWindowService progress,
        ILogger<LevelViewsTabViewModel> logger)
    {
        _revit = revit;
        _service = service;
        _setupTab = setupTab;
        _progress = progress;
        _logger = logger;
    }

    /// <summary>The kind of view this tab creates.</summary>
    protected abstract LevelViewKind Kind { get; }

    /// <summary>The tab's heading in the table area.</summary>
    public abstract string StepTitle { get; }

    protected abstract string EmptyPlanMessage { get; }

    protected abstract string NoDocumentMessage { get; }

    /// <summary>Shown when the tab requires a template and the document has none of the tab's kind.</summary>
    protected virtual string NoTemplatesMessage =>
        "В документе нет шаблонов видов нужного типа — создайте шаблон вида.";

    protected abstract string CreateProgressTitle { get; }

    protected abstract string OpenProgressTitle { get; }

    public ObservableCollection<LevelViewRowViewModel> Rows { get; } = new();

    public ObservableCollection<ViewTemplateOption> Templates { get; } = new();

    /// <summary>The template that will be assigned to every created view, or null when none is chosen.</summary>
    public long? SelectedTemplateId => SelectedTemplate?.Id;

    /// <summary>Whether a real template is chosen; the «Без шаблона» entry does not count as one.</summary>
    public bool HasTemplate => SelectedTemplate?.Id is not null;

    public bool HasNoTemplate => !HasTemplate;

    /// <summary>Whether creating views requires a chosen template; without one the 3D tab falls back to the isolation filter only.</summary>
    protected virtual bool TemplateRequired => true;

    /// <summary>Whether the tab shows the «apply the level filter» checkbox; only the «Планы» tab does.</summary>
    public virtual bool ShowApplyFilterToggle => false;

    /// <summary>The hint of a tab without the template requirement, shown when no template is chosen.</summary>
    protected virtual string NoTemplateHint => SelectTemplateMessage;

    /// <summary>The hint shown under the template combo: a blocker on a tab that requires a template, an explanation otherwise.</summary>
    public string TemplateHint => TemplateRequired
        ? Templates.Count == 0 ? NoTemplatesMessage : SelectTemplateMessage
        : NoTemplateHint;

    partial void OnIsBusyChanged(bool value)
    {
        CreateViewsCommand.NotifyCanExecuteChanged();
        OpenViewsCommand.NotifyCanExecuteChanged();
        OpenRowCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    ///     Persists the chosen template when the user picks another one; the programmatic selection
    ///     restored while the list is rebuilt does not write the document.
    /// </summary>
    partial void OnSelectedTemplateChanged(ViewTemplateOption? value)
    {
        OnPropertyChanged(nameof(HasTemplate));
        OnPropertyChanged(nameof(HasNoTemplate));
        OnPropertyChanged(nameof(TemplateHint));
        CreateViewsCommand.NotifyCanExecuteChanged();

        if (!_suppressPersist)
        {
            _noneChosen = value?.Id is null;
            PersistViewSettings(value?.Id, ApplyFilter);
        }
    }

    /// <summary>
    ///     Persists the checkbox state next to the template, so the choice survives reopening the
    ///     window; the programmatic restore on load does not write the document.
    /// </summary>
    partial void OnApplyFilterChanged(bool value)
    {
        if (!_suppressPersist) PersistViewSettings(SelectedTemplateId, value);
    }

    /// <summary>
    ///     Binds the tab to the active document. Runs synchronously inside the command's API context:
    ///     loads the document's view templates and restores the stored choice, so the window opens
    ///     with the last used template already selected.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        var document = uiApplication.ActiveUIDocument?.Document;
        if (document is null) return;

        try
        {
            var templates = _service.ListTemplates(document, Kind);
            var stored = new LevelSettingsStore(document).Load();
            var storedId = StoredTemplateId(stored);
            var storedApplyFilter = StoredApplyFilter(stored);
            _dispatcher.InvokeIfNeeded(() =>
            {
                RestoreApplyFilter(storedApplyFilter);
                ReplaceTemplates(templates, storedId);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to load the level view templates.");
        }
    }

    /// <summary>
    ///     Rebuilds the table from the current «Настройка» state and refreshes the existence status
    ///     against the document. Called when the tab is selected; the row selection survives.
    /// </summary>
    public void RefreshFromSetupTab()
    {
        var plan = LevelViewPlanBuilder.Build(_setupTab.ToPlanRows(), Kind);
        var selectedTemplateId = SelectedTemplateId;
        var noneChosen = _noneChosen;
        _revit.Post(() =>
        {
            try
            {
                var document = _uiApplication?.ActiveUIDocument?.Document;
                if (document is null)
                {
                    _dispatcher.InvokeIfNeeded(() =>
                    {
                        EmptyMessage = NoDocumentMessage;
                        ReplaceRows(Array.Empty<LevelViewPlanRow>(), new HashSet<string>(StringComparer.Ordinal));
                        ReplaceTemplates(Array.Empty<ViewTemplateOption>(), preferredId: null);
                        SetStatus(NoDocumentMessage, StatusMessageType.Error);
                    });
                    return;
                }

                var existingNames = _service.ListExistingViewNames(document);
                var templates = _service.ListTemplates(document, Kind);
                var storedId = StoredTemplateId(new LevelSettingsStore(document).Load());
                _dispatcher.InvokeIfNeeded(() =>
                {
                    EmptyMessage = EmptyPlanMessage;
                    // An explicit «Без шаблона» wins over the stored id, which may not have been
                    // cleared yet when the document rejected the save.
                    ReplaceTemplates(templates, noneChosen ? null : selectedTemplateId ?? storedId);
                    ReplaceRows(plan, existingNames);
                    SetStatus(string.Empty, StatusMessageType.Info);
                });
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to refresh the level views.");
                _dispatcher.InvokeIfNeeded(() => SetStatus($"Не удалось обновить виды: {exception.Message}", StatusMessageType.Error));
            }
        });
    }

    /// <summary>
    ///     Selects or clears the selection flag on every row.
    /// </summary>
    public void SelectAll(bool select)
    {
        foreach (var row in Rows)
            row.IsSelected = select;
    }

    /// <summary>
    ///     Replaces the template list and restores the preferred choice when it is still present. A tab
    ///     without the template requirement additionally offers the «Без шаблона» entry; a null
    ///     preferred id restores it. The programmatic selection must not write the document, so
    ///     persistence is suppressed.
    /// </summary>
    private void ReplaceTemplates(IReadOnlyList<ViewTemplateOption> templates, long? preferredId)
    {
        _suppressPersist = true;
        try
        {
            Templates.Clear();
            if (!TemplateRequired) Templates.Add(ViewTemplateOption.None);
            foreach (var template in templates) Templates.Add(template);
            SelectedTemplate = Templates.FirstOrDefault(template => template.Id == preferredId);
        }
        finally
        {
            _suppressPersist = false;
        }

        // SelectedTemplate may stay the same object-wise, yet the list may have become empty or
        // filled; the hint and the command state depend on both.
        OnPropertyChanged(nameof(HasTemplate));
        OnPropertyChanged(nameof(HasNoTemplate));
        OnPropertyChanged(nameof(TemplateHint));
        CreateViewsCommand.NotifyCanExecuteChanged();
    }
}
