using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.LinkedElementFinder.Core.Results;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Tables;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: one row per resolved element id, the run summary and the
///     commands that show the rows in the 3D view or select them in the current document.
/// </summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    private const string NoRunMessage = "Запустите поиск, чтобы увидеть результаты.";
    private const string NoElementsMessage = "Поиск не вернул ни одной строки.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";
    private const string NoDocumentMessage = "Откройте документ, чтобы показать элементы.";
    private const string NoRowsMessage = "В таблице нет строк.";

    private const string OtherDocumentMessage =
        "Результаты относятся к другому документу — переключитесь на него или выполните поиск заново.";

    private const string NoHostRowsMessage =
        "Среди выбранных строк нет элементов текущего документа — показываю связи в 3D.";

    private const string NoGeometryMessage = "У найденных элементов нет пригодной геометрии — показать в 3D нечего.";

    /// <summary>
    ///     The largest selection that is applied to Revit in one call: <c>SetElementIds</c>/
    ///     <c>ShowElements</c> on tens of thousands of elements blocks the UI for minutes.
    /// </summary>
    private const int MaxSelectInRevitCount = 10_000;

    private readonly ILinkedElementViewService _viewService;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<ResultsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private IReadOnlyList<ResultRowViewModel> _selectedRows = Array.Empty<ResultRowViewModel>();
    private UIApplication? _uiApplication;
    private AppSettings? _loadedSettings;
    private TableFilterController? _tableFilter;
    private string? _sourceDocumentKey;
    private bool _hasRun;

    [ObservableProperty] private SearchSummary? _summary;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = NoRunMessage;

    /// <summary>Creates the tab view model.</summary>
    public ResultsTabViewModel(
        ILinkedElementViewService viewService,
        RevitTaskExecutor revit,
        ILogger<ResultsTabViewModel> logger)
    {
        _viewService = viewService;
        _revit = revit;
        _logger = logger;
        Rows = CollectionViewSource.GetDefaultView(AllRows);
    }

    /// <summary>Every row of the last run, before filtering.</summary>
    public BulkObservableCollection<ResultRowViewModel> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table.</summary>
    public ICollectionView Rows { get; }

    /// <summary>The counters of the last run.</summary>
    public string SummaryText => Summary is null ? string.Empty : SearchSummaryText.Format(Summary);

    /// <summary>
    ///     The key of the document that produced the current rows; null when there was no run. The
    ///     main view model syncs its own key from it, so a run made after a document switch is not
    ///     cleared by the next window open.
    /// </summary>
    public string? SourceDocumentKey => _sourceDocumentKey;

    /// <summary>
    ///     The live plugin settings; the settings tab's edits are applied before the view is shown.
    ///     Assigned by <see cref="MainViewModel" />.
    /// </summary>
    public Func<AppSettings>? SettingsProvider { get; set; }

    /// <summary>Keeps the UI application the commands run against; called on every window open.</summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>Keeps the settings loaded on the window open; the provider supersedes them.</summary>
    public void ApplySettings(AppSettings settings) => _loadedSettings = settings;

    /// <summary>
    ///     Replaces the table contents with a new run's results. The filters are kept, so a repeated
    ///     run updates the table under the same filters, and the document that produced the rows is
    ///     remembered, so the selection command cannot hit same-numbered ids in another document.
    /// </summary>
    public void ShowRows(IReadOnlyList<LinkedSearchRow> rows, SearchSummary summary, string? sourceDocumentKey)
    {
        _hasRun = true;
        _sourceDocumentKey = sourceDocumentKey;
        Summary = summary;

        AllRows.ReplaceAll(rows.Select(row => new ResultRowViewModel(row)));

        ClearSelection();
        UpdateEmptyState();

        var message = SearchSummaryText.Format(summary);
        SetStatus(message, summary.Errors > 0);
    }

    /// <summary>Clears the rows, the run summary and the header filters.</summary>
    public void Clear()
    {
        _hasRun = false;
        _sourceDocumentKey = null;
        Summary = null;

        AllRows.ReplaceAll(Array.Empty<ResultRowViewModel>());
        _tableFilter?.ClearAllFilters();

        ClearSelection();
        UpdateEmptyState();
        SetStatus(string.Empty, false);
    }

    /// <summary>
    ///     Wires the table's header filters: every filter change refreshes the empty state.
    /// </summary>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        controller.Changed += (_, _) => _dispatcher.InvokeIfNeeded(UpdateEmptyState);
    }

    /// <summary>Remembers the rows selected in the table.</summary>
    public void SetSelectedRows(IReadOnlyList<ResultRowViewModel> rows)
    {
        _selectedRows = rows;
        HasSelection = rows.Count > 0;
    }

    [RelayCommand]
    private void ShowSelected()
    {
        if (_selectedRows.Count == 0)
        {
            SetStatus("Отметьте строки в таблице.", true);
            return;
        }

        ShowInView(_selectedRows.Select(row => row.Row).ToList());
    }

    [RelayCommand]
    private void ShowAll()
    {
        if (AllRows.Count == 0)
        {
            SetStatus(NoRowsMessage, true);
            return;
        }

        ShowInView(AllRows.Select(row => row.Row).ToList());
    }

    [RelayCommand]
    private void ShowRow(ResultRowViewModel? row)
    {
        if (row is null) return;

        ShowInView(new[] { row.Row });
    }

    [RelayCommand]
    private void CopyIds()
    {
        var rows = _selectedRows.Count > 0 ? _selectedRows : AllRows.ToList();
        if (rows.Count == 0)
        {
            SetStatus(NoRowsMessage, true);
            return;
        }

        try
        {
            Clipboard.SetText(string.Join(Environment.NewLine, rows.Select(row => row.Id)));
            SetStatus($"Скопировано Id: {rows.Count}.", false);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "LinkedElementFinder: не удалось скопировать Id в буфер обмена.");
            SetStatus($"Не удалось скопировать Id: {exception.Message}", true);
        }
    }

    [RelayCommand]
    private void SelectInModel()
    {
        if (IsBusy) return;

        var rows = _selectedRows.Count > 0 ? _selectedRows : AllRows.ToList();
        if (rows.Count == 0)
        {
            SetStatus(NoRowsMessage, true);
            return;
        }

        var hostRows = rows.Where(row => row.IsHostDocument && row.Status.IsFound()).ToList();
        if (hostRows.Count == 0)
        {
            SetStatus(NoHostRowsMessage, false);
            ShowInView(rows.Select(row => row.Row).ToList());
            return;
        }

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        var elementIds = hostRows
            .Select(row => row.ElementId)
            .Distinct()
            .Where(id => id > 0)
            .ToList();

        if (elementIds.Count > MaxSelectInRevitCount)
        {
            SetStatus(
                $"Выделение в Revit ограничено {MaxSelectInRevitCount} элементами, отмечено {elementIds.Count}.",
                true);
            return;
        }

        IsBusy = true;
        _revit.Post(() =>
        {
            try
            {
                var uiDocument = uiApplication.ActiveUIDocument;
                if (uiDocument is null)
                {
                    FinishSelection(NoDocumentMessage, true);
                    return;
                }

                var document = uiDocument.Document;
                if (!IsSourceDocument(document))
                {
                    FinishSelection(OtherDocumentMessage, true);
                    return;
                }

                var ids = elementIds
                    .Select(id => id.ToElementId())
                    .Where(elementId => document.GetElement(elementId) is not null)
                    .ToList();

                if (ids.Count == 0)
                {
                    FinishSelection("Элементы не найдены в открытом документе.", true);
                    return;
                }

                uiDocument.Selection.SetElementIds(ids);
                uiDocument.ShowElements(ids);

                FinishSelection($"Выделено {ids.Count} элементов в текущем документе.", false);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "LinkedElementFinder: не удалось выделить элементы в текущем документе.");
                FinishSelection($"Не удалось выделить элементы: {exception.Message}", true);
            }
        });
    }

    private void ShowInView(IReadOnlyList<LinkedSearchRow> rows)
    {
        if (IsBusy) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        var showable = rows.Where(row => row.HasBounds).ToList();
        if (showable.Count == 0)
        {
            SetStatus(NoGeometryMessage, true);
            return;
        }

        var settings = CurrentSettings();
        IsBusy = true;

        _revit.Post(() =>
        {
            ViewShowResult result;
            try
            {
                // The window is modeless: the document may have changed since the search ran. Showing
                // the rows of document A in document B would build a view with foreign coordinates.
                var currentDocument = uiApplication.ActiveUIDocument?.Document;
                if (currentDocument is null)
                {
                    FinishSelection(NoDocumentMessage, true);
                    return;
                }

                if (!IsSourceDocument(currentDocument))
                {
                    FinishSelection(OtherDocumentMessage, true);
                    return;
                }

                result = _viewService.Show(uiApplication, showable, settings);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "LinkedElementFinder: не удалось показать результаты в 3D.");
                result = ViewShowResult.Failed(exception.Message);
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;

                if (!result.Success)
                {
                    SetStatus($"Не удалось показать в 3D: {result.Message}", true);
                    return;
                }

                var message = BuildShowMessage(result, showable.Count, settings.OpenViewAfterSearch);
                SetStatus(result.Message is null ? message : $"{message} {result.Message}", false);
            });
        });
    }

    private static string BuildShowMessage(ViewShowResult result, int count, bool viewOpened)
    {
        var viewName = string.IsNullOrWhiteSpace(result.ViewName) ? null : result.ViewName;

        if (!viewOpened)
            return viewName is null
                ? $"3D-вид подготовлен для {count} элементов (открытие отключено в настройках)."
                : $"3D-вид «{viewName}» подготовлен для {count} элементов (открытие отключено в настройках).";

        return viewName is null
            ? $"Показано в 3D: {count} элементов."
            : $"Показано в 3D: {count} элементов, вид «{viewName}».";
    }

    private void FinishSelection(string message, bool isError) =>
        _dispatcher.InvokeIfNeeded(() =>
        {
            IsBusy = false;
            SetStatus(message, isError);
        });

    private AppSettings CurrentSettings() => SettingsProvider?.Invoke() ?? _loadedSettings ?? new AppSettings();

    private bool IsSourceDocument(Document document) =>
        _sourceDocumentKey is not null
        && string.Equals(_sourceDocumentKey, DocumentIdentity.Key(document), StringComparison.Ordinal);

    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;
        EmptyMessage = !_hasRun
            ? NoRunMessage
            : AllRows.Count == 0
                ? NoElementsMessage
                : NoMatchesMessage;
    }

    private void ClearSelection()
    {
        _selectedRows = Array.Empty<ResultRowViewModel>();
        HasSelection = false;
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsError = isError;
    }

    partial void OnSummaryChanged(SearchSummary? value) => OnPropertyChanged(nameof(SummaryText));
}
