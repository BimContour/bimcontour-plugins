using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Core.Summary;
using BimContour.Revit.ModelComparer.Models;
using BimContour.Revit.ModelComparer.Services;
using BimContour.Revit.Ui.Collections;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Tables;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     Represents the «Результаты» tab: one row per reported difference, the summary of the last
///     run and the commands that select the elements in the old or the new model.
/// </summary>
public sealed partial class ResultsTabViewModel : ObservableObject
{
    private const string NoRunMessage = "Выполните сравнение, чтобы увидеть результаты.";
    private const string NoDifferencesMessage = "Различий не найдено.";
    private const string NoMatchesMessage = "Ничего не найдено по заданным фильтрам.";
    private const string NoRowsMessage = "В таблице нет строк.";
    private const string NoOriginalElementsMessage = "В старой модели нет элементов для выделения.";
    private const string NoModifiedElementsMessage = "В новой модели нет элементов для выделения.";
    private const string NoApplicationMessage = "Окно плагина не привязано к Revit — откройте его заново.";

    private const string LinkedElementsOnlyMessage =
        "Элементы связанных моделей нельзя выделить в Revit — выделите их в самой связанной модели.";

    private const string SkippedLinkRowsPrefix = " Пропущено элементов из связей: ";

    private readonly ModelSelectionService _selectionService;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<ResultsTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private IReadOnlyList<ResultRowViewModel> _selectedRows = Array.Empty<ResultRowViewModel>();
    private ComparisonRunResult? _run;
    private TableFilterController? _tableFilter;
    private UIApplication? _uiApplication;
    private bool _hasRun;

    [ObservableProperty] private string _summaryText = string.Empty;
    [ObservableProperty] private string _selectionMessage = string.Empty;
    [ObservableProperty] private bool _isSelectionError;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = NoRunMessage;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="revit">Runs the selection on the Revit main thread.</param>
    /// <param name="selectionService">Selects the reported elements in the target model.</param>
    /// <param name="logger">The plugin log.</param>
    public ResultsTabViewModel(
        RevitTaskExecutor revit,
        ModelSelectionService selectionService,
        ILogger<ResultsTabViewModel> logger)
    {
        _revit = revit;
        _selectionService = selectionService;
        _logger = logger;
        Rows = CollectionViewSource.GetDefaultView(AllRows);
    }

    /// <summary>Every row of the last run, before filtering.</summary>
    public BulkObservableCollection<ResultRowViewModel> AllRows { get; } = new();

    /// <summary>The filtered view bound to the table.</summary>
    public ICollectionView Rows { get; }

    /// <summary>
    ///     Keeps the UI application the selection command works against; called on every window
    ///     open, because the document activation goes through the live Revit session.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>
    ///     Replaces the table with the results of a new run. The filters are kept, so a repeated run
    ///     updates the table under the same filters.
    /// </summary>
    /// <param name="run">The comparison result with the document keys the selection acts on.</param>
    /// <exception cref="ArgumentNullException"><paramref name="run" /> is <see langword="null" />.</exception>
    public void ShowReport(ComparisonRunResult run)
    {
        if (run is null) throw new ArgumentNullException(nameof(run));

        _run = run;
        _hasRun = true;
        SummaryText = ComparisonSummaryText.Format(run.Report.Summary);

        var rows = new List<ResultRowViewModel>(run.Report.Rows.Count);
        foreach (var row in run.Report.Rows) rows.Add(new ResultRowViewModel(row));

        AllRows.ReplaceAll(rows);

        ClearSelection();
        UpdateEmptyState();
        SetSelectionMessage(string.Empty, false);
    }

    /// <summary>Clears the rows, the run summary and the header filters.</summary>
    public void Clear()
    {
        _run = null;
        _hasRun = false;
        SummaryText = string.Empty;

        AllRows.ReplaceAll(Array.Empty<ResultRowViewModel>());
        _tableFilter?.ClearAllFilters();

        ClearSelection();
        UpdateEmptyState();
        SetSelectionMessage(string.Empty, false);
    }

    /// <summary>
    ///     Wires the table's header filters: every filter change refreshes the empty state.
    /// </summary>
    /// <param name="controller">The filter controller of the results grid.</param>
    public void AttachTableFilter(TableFilterController controller)
    {
        if (_tableFilter is not null) return;

        _tableFilter = controller;
        controller.Changed += (_, _) => _dispatcher.InvokeIfNeeded(UpdateEmptyState);
    }

    /// <summary>Remembers the rows selected in the table.</summary>
    /// <param name="rows">The rows currently selected in the results grid.</param>
    public void SetSelectedRows(IReadOnlyList<ResultRowViewModel> rows)
    {
        _selectedRows = rows;
        HasSelection = rows.Count > 0;
    }

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectInOriginal()
    {
        if (_run is not { } run)
        {
            SetSelectionMessage(NoRunMessage, true);
            return;
        }

        var ids = CollectIds(GetActionRows(), ComparisonModelSide.Original, out var skippedLinkCount);
        if (ids.Count == 0)
        {
            SetSelectionMessage(skippedLinkCount > 0 ? LinkedElementsOnlyMessage : NoOriginalElementsMessage, true);
            return;
        }

        SelectElements(run.OriginalDocumentKey, ids, skippedLinkCount);
    }

    [RelayCommand(CanExecute = nameof(CanSelect))]
    private void SelectInNew()
    {
        if (_run is not { } run)
        {
            SetSelectionMessage(NoRunMessage, true);
            return;
        }

        var ids = CollectIds(GetActionRows(), ComparisonModelSide.Modified, out var skippedLinkCount);
        if (ids.Count == 0)
        {
            SetSelectionMessage(skippedLinkCount > 0 ? LinkedElementsOnlyMessage : NoModifiedElementsMessage, true);
            return;
        }

        SelectElements(run.ModifiedDocumentKey, ids, skippedLinkCount);
    }

    [RelayCommand]
    private void SelectRow(ResultRowViewModel? row)
    {
        if (row is null || IsBusy || _run is not { } run) return;

        // The id of a linked element addresses the linked document, not the compared model: there is
        // nothing to select in Revit even though the row has an id.
        if (row.IsFromLink)
        {
            SetSelectionMessage(LinkedElementsOnlyMessage, true);
            return;
        }

        // An element that exists in both models is shown in the new one, as the row displays it.
        if (row.ModifiedElementId is { } modifiedId)
        {
            SelectElements(run.ModifiedDocumentKey, new[] { modifiedId }, 0);
            return;
        }

        if (row.OriginalElementId is { } originalId)
            SelectElements(run.OriginalDocumentKey, new[] { originalId }, 0);
    }

    [RelayCommand]
    private void CopyIds()
    {
        var rows = GetActionRows();
        if (rows.Count == 0)
        {
            SetSelectionMessage(NoRowsMessage, true);
            return;
        }

        try
        {
            var text = string.Join(
                Environment.NewLine,
                rows.Select(row => $"{row.OriginalIdText};{row.ModifiedIdText}"));
            Clipboard.SetText(text);
            SetSelectionMessage($"Скопировано строк: {rows.Count}.", false);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ModelComparer: не удалось скопировать Id в буфер обмена.");
            SetSelectionMessage($"Не удалось скопировать Id: {exception.Message}", true);
        }
    }

    private bool CanSelect() => !IsBusy;

    /// <summary>
    ///     The rows an action applies to: the selected ones, otherwise every row visible under the
    ///     column filters.
    /// </summary>
    private List<ResultRowViewModel> GetActionRows()
    {
        if (_selectedRows.Count > 0) return _selectedRows.ToList();
        return Rows.Cast<ResultRowViewModel>().ToList();
    }

    /// <summary>
    ///     The element ids of the given side the action may select: the rows of the compared model
    ///     itself. A row of a loaded linked model is skipped — its id addresses the linked document and
    ///     cannot be selected in the compared one — and counted, so the selection message tells the
    ///     user how many rows the action left out.
    /// </summary>
    private static List<long> CollectIds(
        IEnumerable<ResultRowViewModel> rows,
        ComparisonModelSide side,
        out int skippedLinkCount)
    {
        var elementIds = new List<long>();
        var seenIds = new HashSet<long>();
        skippedLinkCount = 0;

        foreach (var row in rows)
        {
            var elementId = side == ComparisonModelSide.Original ? row.OriginalElementId : row.ModifiedElementId;
            if (elementId is not { } id || id <= 0) continue;

            if (row.IsFromLink)
            {
                skippedLinkCount++;
                continue;
            }

            if (seenIds.Add(id)) elementIds.Add(id);
        }

        return elementIds;
    }

    private static string WithSkippedLinkRows(string message, int skippedLinkCount) =>
        skippedLinkCount > 0 ? $"{message}{SkippedLinkRowsPrefix}{skippedLinkCount}." : message;

    private void SelectElements(string targetDocumentKey, IReadOnlyList<long> elementIds, int skippedLinkCount)
    {
        if (elementIds.Count > ModelComparerConstants.MaxSelectInRevitCount)
        {
            SetSelectionMessage(
                $"Выделение ограничено {ModelComparerConstants.MaxSelectInRevitCount} элементами, отобрано {elementIds.Count}. Сузьте выбор фильтрами.",
                true);
            return;
        }

        var uiApplication = _uiApplication;
        if (uiApplication is null)
        {
            SetSelectionMessage(NoApplicationMessage, true);
            return;
        }

        IsBusy = true;
        SetSelectionMessage("Выделение элементов в модели…", false);
        _revit.Post(() =>
        {
            SelectionOutcome outcome;
            try
            {
                outcome = _selectionService.Select(uiApplication, targetDocumentKey, elementIds);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "ModelComparer: не удалось выделить элементы в модели.");
                outcome = SelectionOutcome.Failed($"Не удалось выделить элементы: {exception.Message}");
            }

            _dispatcher.InvokeIfNeeded(() =>
            {
                IsBusy = false;
                SetSelectionMessage(WithSkippedLinkRows(outcome.Message, skippedLinkCount), !outcome.Success);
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

        EmptyMessage = AllRows.Count == 0 ? NoDifferencesMessage : NoMatchesMessage;
    }

    private void ClearSelection()
    {
        _selectedRows = Array.Empty<ResultRowViewModel>();
        HasSelection = false;
    }

    private void SetSelectionMessage(string message, bool isError)
    {
        SelectionMessage = message;
        IsSelectionError = isError;
    }

    partial void OnIsBusyChanged(bool value)
    {
        SelectInOriginalCommand.NotifyCanExecuteChanged();
        SelectInNewCommand.NotifyCanExecuteChanged();
    }
}
