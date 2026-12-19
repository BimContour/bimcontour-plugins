using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.DuplicateFinder.Core.Deletion;
using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Summary;
using BimContour.Revit.DuplicateFinder.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Tables;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.DuplicateFinder.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: one row per element of a duplicate group, the run summary and
///     the commands that select or delete the elements in the model or copy their ids.
/// </summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    private const string NoDocumentMessage = "Откройте документ, чтобы выделить элементы.";
    private const string NoDocumentForDeleteMessage = "Откройте документ, чтобы удалить дубли.";
    private const string NoRunMessage = "Запустите проверку, чтобы увидеть результаты.";
    private const string NoElementsMessage = "Элементов в выбранных категориях нет.";
    private const string NoDuplicatesMessage = "Дублей не найдено — все элементы уникальны по геометрии.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";
    private const string NoRowsMessage = "В таблице нет строк.";
    private const string NoSelectionForDeleteMessage = "Отметьте строки в таблице для удаления.";
    private const string NoSelectionForSelectMessage = "Отметьте строки в таблице для выделения в модели.";
    private const string UnreadableDeleteIdsMessage =
        "Id выбранных элементов не читаются в этой версии Revit (на R22/R23 большие Id приходят отрицательными) — удалить их нельзя.";

    private readonly ElementSelectionService _selectionService;
    private readonly ElementDeletionService _deletionService;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<ResultsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly SelectAllTracker<ResultRowViewModel> _selectAll;

    private UIApplication? _uiApplication;
    private TableFilterController? _tableFilter;
    private string? _sourceDocumentKey;
    private bool _hasRun;

    [ObservableProperty] private DuplicateReport? _summary;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool? _isAllSelected;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = NoRunMessage;

    /// <summary>Creates the tab view model.</summary>
    public ResultsTabViewModel(
        ElementSelectionService selectionService,
        ElementDeletionService deletionService,
        RevitTaskExecutor revit,
        ILogger<ResultsTabViewModel> logger)
    {
        _selectionService = selectionService;
        _deletionService = deletionService;
        _revit = revit;
        _logger = logger;
        Rows = CollectionViewSource.GetDefaultView(AllRows);
        _selectAll = new SelectAllTracker<ResultRowViewModel>(
            row => row.IsSelected,
            (row, value) => row.IsSelected = value,
            value => IsAllSelected = value);
    }

    /// <summary>Every row of the last run, before filtering.</summary>
    public BulkObservableCollection<ResultRowViewModel> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table.</summary>
    public ICollectionView Rows { get; }

    /// <summary>The counters of the last run.</summary>
    public string SummaryText => Summary is null ? string.Empty : DuplicateSummaryText.Format(Summary);

    /// <summary>Raised after a deletion changed the report the table shows.</summary>
    public event Action<DuplicateReport>? ReportUpdated;

    /// <summary>
    ///     The key of the document that produced the current rows; null when there was no run. The
    ///     main view model syncs its own key from it, so a run made after a document switch is not
    ///     cleared by the next window open.
    /// </summary>
    public string? SourceDocumentKey => _sourceDocumentKey;

    /// <summary>Keeps the UI application the commands run against; called on every window open.</summary>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Replaces the table contents with a new run's results. The filters are kept, so a repeated
    ///     run updates the table under the same filters, and the document that produced the rows is
    ///     remembered, so the selection command cannot hit same-numbered ids in another document.
    /// </summary>
    public void ShowReport(DuplicateReport report, string documentKey)
    {
        if (report is null) throw new ArgumentNullException(nameof(report));

        _hasRun = true;
        _sourceDocumentKey = documentKey;
        Summary = report;

        AllRows.ReplaceAll(CreateRows(report));
        _selectAll.Track(VisibleRows());

        UpdateEmptyState();
        SetStatus(DuplicateSummaryText.Format(report), false);
    }

    /// <summary>Clears the rows, the run summary and the header filters.</summary>
    public void Clear()
    {
        _hasRun = false;
        _sourceDocumentKey = null;
        Summary = null;

        AllRows.ReplaceAll(Array.Empty<ResultRowViewModel>());
        _selectAll.Track(Array.Empty<ResultRowViewModel>());
        _tableFilter?.ClearAllFilters();

        UpdateEmptyState();
        SetStatus(string.Empty, false);
    }

    /// <summary>
    ///     Wires the table's header filters: every filter change refreshes the empty state and the
    ///     header master checkbox, which tracks only the rows currently visible through the filters.
    /// </summary>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        controller.Changed += (_, _) => _dispatcher.InvokeIfNeeded(() =>
        {
            _selectAll.Track(VisibleRows());
            UpdateEmptyState();
        });
    }

    [RelayCommand]
    private void SelectInModel()
    {
        if (IsBusy) return;

        var rows = CheckedRows();
        if (rows.Count == 0)
        {
            SetStatus(AllRows.Count == 0 ? NoRowsMessage : NoSelectionForSelectMessage, true);
            return;
        }

        SelectRows(rows.Select(row => row.ElementId).ToList());
    }

    [RelayCommand]
    private void SelectRow(ResultRowViewModel? row)
    {
        if (row is null || IsBusy) return;

        SelectRows(new[] { row.ElementId });
    }

    [RelayCommand]
    private void CopyIds()
    {
        var rows = CheckedRows();
        if (rows.Count == 0) rows = VisibleRows();
        if (rows.Count == 0)
        {
            SetStatus(NoRowsMessage, true);
            return;
        }

        try
        {
            Clipboard.SetText(string.Join(
                Environment.NewLine,
                rows.Select(row => row.ElementId.ToString(CultureInfo.InvariantCulture))));
            SetStatus($"Скопировано Id: {rows.Count}.", false);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "DuplicateFinder: не удалось скопировать Id в буфер обмена.");
            SetStatus($"Не удалось скопировать Id: {exception.Message}", true);
        }
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (IsBusy) return;

        var rows = CheckedRows();
        if (rows.Count == 0)
        {
            SetStatus(NoSelectionForDeleteMessage, true);
            return;
        }

        var plan = DuplicateDeletionPlanner.Plan(
            Summary ?? DuplicateReport.Empty,
            rows.Select(row => row.ElementId));
        if (!plan.HasActions)
        {
            SetStatus(DescribeNoDeletion(plan), true);
            return;
        }

        if (!ConfirmDeletion(BuildConfirmationText(plan))) return;

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentForDeleteMessage, true);
            return;
        }

        var sourceDocumentKey = _sourceDocumentKey;
        IsBusy = true;
        _revit.Post(() =>
        {
            DeletionResult result;
            try
            {
                result = _deletionService.Delete(uiApplication, plan.DeleteIds, sourceDocumentKey);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "DuplicateFinder: не удалось удалить дубли.");
                result = DeletionResult.Failed($"Не удалось удалить элементы: {exception.Message}");
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;
                if (!result.Success)
                {
                    SetStatus(result.Message, true);
                    return;
                }

                ApplyDeletion(result);
            });
        });
    }

    private void SelectRows(IReadOnlyList<long> elementIds)
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetStatus(NoDocumentMessage, true);
            return;
        }

        if (elementIds.Count > DuplicateFinderConstants.MaxSelectInRevitCount)
        {
            SetStatus(
                $"Выделение в Revit ограничено {DuplicateFinderConstants.MaxSelectInRevitCount} элементами, отмечено {elementIds.Count}.",
                true);
            return;
        }

        var sourceDocumentKey = _sourceDocumentKey;
        IsBusy = true;
        _revit.Post(() =>
        {
            SelectionResult result;
            try
            {
                result = _selectionService.Select(uiApplication, elementIds, sourceDocumentKey);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "DuplicateFinder: не удалось выделить элементы в модели.");
                result = SelectionResult.Failed($"Не удалось выделить элементы: {exception.Message}");
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;
                SetStatus(result.Message, !result.Success);
            });
        });
    }

    private void UpdateEmptyState()
    {
        IsEmpty = Rows.IsEmpty;

        if (!_hasRun)
        {
            EmptyMessage = NoRunMessage;
            return;
        }

        if (AllRows.Count > 0)
        {
            EmptyMessage = NoMatchesMessage;
            return;
        }

        EmptyMessage = Summary is { ElementCount: 0 } ? NoElementsMessage : NoDuplicatesMessage;
    }

    private void ApplyDeletion(DeletionResult result)
    {
        if (Summary is { } report)
        {
            var updated = DuplicateDeletionPlanner.RemoveDeleted(report, result.DeletedIds);
            Summary = updated;
            AllRows.ReplaceAll(CreateRows(updated));
            _selectAll.Track(VisibleRows());
            UpdateEmptyState();
            ReportUpdated?.Invoke(updated);
        }

        var message = result.Message;
        if (Summary is { } current)
        {
            message += current.ClusterCount == 0
                ? " Дублей в результатах не осталось."
                : $" Осталось групп дублей: {current.ClusterCount}.";
        }

        SetStatus(message, false);
    }

    private static List<ResultRowViewModel> CreateRows(DuplicateReport report)
    {
        var rows = new List<ResultRowViewModel>();
        foreach (var cluster in report.Clusters)
            foreach (var member in cluster.Members)
                rows.Add(new ResultRowViewModel(cluster.Number, cluster.Kind, member));
        return rows;
    }

    private static string DescribeNoDeletion(DuplicateDeletionPlan plan)
    {
        if (plan.SkippedUnreadableCount > 0) return UnreadableDeleteIdsMessage;
        if (plan.SkippedPrimaryCount > 0) return "Основной элемент группы не удаляется — отметьте строки «Дубль».";
        return "В выбранных строках нет элементов для удаления.";
    }

    private static string BuildConfirmationText(DuplicateDeletionPlan plan)
    {
        var lines = new List<string>
        {
            "Удалить выделенные элементы из модели?",
            string.Empty,
            $"Будет удалено элементов: {plan.DeleteCount}.",
            "Если отмечены все строки группы, её основной элемент остаётся в модели."
        };

        if (plan.SkippedPrimaryCount > 0)
            lines.Add($"Основные элементы групп останутся: {plan.SkippedPrimaryCount}.");
        if (plan.SkippedUnreadableCount > 0)
            lines.Add($"Пропущено Id, не читаемых в этой версии Revit: {plan.SkippedUnreadableCount}.");
        if (plan.SkippedUnknownCount > 0)
            lines.Add($"Пропущено строк вне текущих групп: {plan.SkippedUnknownCount}.");

        lines.Add(string.Empty);
        lines.Add("Действие можно отменить в Revit (Ctrl+Z).");
        return string.Join(Environment.NewLine, lines);
    }

    private static bool ConfirmDeletion(string message)
    {
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
        var result = owner is null
            ? MessageBox.Show(
                message,
                DuplicateFinderPlugin.DisplayName,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning)
            : MessageBox.Show(
                owner,
                message,
                DuplicateFinderPlugin.DisplayName,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
        return result == MessageBoxResult.Yes;
    }

    /// <summary>The rows shown by the table under the active column filters.</summary>
    private List<ResultRowViewModel> VisibleRows() => Rows.OfType<ResultRowViewModel>().ToList();

    /// <summary>The checked rows the table commands apply to: checked and currently visible.</summary>
    private List<ResultRowViewModel> CheckedRows() =>
        VisibleRows().Where(row => row.IsSelected).ToList();

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsError = isError;
    }

    partial void OnSummaryChanged(DuplicateReport? value) => OnPropertyChanged(nameof(SummaryText));

    partial void OnIsAllSelectedChanged(bool? value) => _selectAll.Apply(value);
}
