using System.Collections.ObjectModel;
using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Models;
using BimContour.Revit.ModelComparer.Services;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using OxyPlot;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     Represents the «Дашборд» tab: the counters of the last comparison (including the geometry
///     dimension), the pie diagrams, the breakdown by category and the commands that select the
///     reported elements in the old or the new model.
/// </summary>
public sealed partial class DashboardTabViewModel : ObservableObject
{
    private const string NoRunMessage = "Выполните сравнение, чтобы увидеть сводку.";
    private const string NoDifferencesMessage = "Расхождений не найдено.";
    private const string NoElementsMessage = "Нет элементов для выделения в выбранной модели.";
    private const string NoApplicationMessage = "Окно плагина не привязано к Revit — откройте его заново.";

    private const string LinkedElementsOnlyMessage =
        "Элементы связанных моделей нельзя выделить в Revit — выделите их в самой связанной модели.";

    private const string SkippedLinkRowsPrefix = " Пропущено элементов из связей: ";

    private readonly ModelSelectionService _selectionService;
    private readonly RevitTaskExecutor _revit;
    private readonly ILogger<DashboardTabViewModel> _logger;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private ComparisonRunResult? _run;
    private UIApplication? _uiApplication;

    [ObservableProperty] private int _originalCount;
    [ObservableProperty] private int _modifiedCount;
    [ObservableProperty] private int _matchedCount;
    [ObservableProperty] private int _onlyInOriginalCount;
    [ObservableProperty] private int _onlyInModifiedCount;
    [ObservableProperty] private int _codeChangedCount;
    [ObservableProperty] private int _codeAddedCount;
    [ObservableProperty] private int _codeLostCount;
    [ObservableProperty] private int _geometryChangedCount;
    [ObservableProperty] private int _geometryEqualCount;
    [ObservableProperty] private int _geometryUnavailableCount;
    [ObservableProperty] private int _differenceCount;
    [ObservableProperty] private string _geometryTotalsText = string.Empty;
    [ObservableProperty] private string _originalTitle = string.Empty;
    [ObservableProperty] private string _modifiedTitle = string.Empty;
    [ObservableProperty] private string _linksSummary = string.Empty;
    [ObservableProperty] private bool _hasLinksSummary;
    [ObservableProperty] private bool _hasReport;
    [ObservableProperty] private bool _hasGeometryReport;
    [ObservableProperty] private bool _hasCharts;
    [ObservableProperty] private PlotModel _statusChart = ComparisonChartFactory.CreateEmpty();
    [ObservableProperty] private PlotModel _geometryChart = ComparisonChartFactory.CreateEmpty();
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _selectionMessage = string.Empty;
    [ObservableProperty] private bool _isSelectionError;
    [ObservableProperty] private bool _isEmpty = true;
    [ObservableProperty] private string _emptyMessage = NoRunMessage;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="revit">Runs the selection on the Revit main thread.</param>
    /// <param name="selectionService">Selects the reported elements in the target model.</param>
    /// <param name="logger">The plugin log.</param>
    public DashboardTabViewModel(
        RevitTaskExecutor revit,
        ModelSelectionService selectionService,
        ILogger<DashboardTabViewModel> logger)
    {
        _revit = revit;
        _selectionService = selectionService;
        _logger = logger;
    }

    /// <summary>The categories with at least one reported difference, most differences first.</summary>
    public ObservableCollection<CategorySummaryRowViewModel> Categories { get; } = new();

    /// <summary>
    ///     Keeps the UI application the selection commands work against; called on every window
    ///     open, because the document activation goes through the live Revit session.
    /// </summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Attach(UIApplication uiApplication) => _uiApplication = uiApplication;

    /// <summary>Shows the outcome of a new comparison.</summary>
    /// <param name="run">The comparison result with the document keys the selection acts on.</param>
    /// <exception cref="ArgumentNullException"><paramref name="run" /> is <see langword="null" />.</exception>
    public void ShowReport(ComparisonRunResult run)
    {
        if (run is null) throw new ArgumentNullException(nameof(run));

        _run = run;

        var summary = run.Report.Summary;
        OriginalCount = summary.OriginalElementCount;
        ModifiedCount = summary.ModifiedElementCount;
        MatchedCount = summary.MatchedCount;
        OnlyInOriginalCount = summary.OnlyInOriginalCount;
        OnlyInModifiedCount = summary.OnlyInModifiedCount;
        CodeChangedCount = summary.CodeChangedCount;
        CodeAddedCount = summary.CodeAddedCount;
        CodeLostCount = summary.CodeLostCount;
        GeometryChangedCount = summary.GeometryChangedCount;
        GeometryEqualCount = summary.GeometryEqualCount;
        GeometryUnavailableCount = summary.GeometryUnavailableCount;
        GeometryTotalsText = FormatGeometryTotals(summary);
        DifferenceCount = summary.DifferenceCount;
        OriginalTitle = run.OriginalTitle;
        ModifiedTitle = run.ModifiedTitle;
        LinksSummary = run.IncludeLinkedElements
            ? LinkSummaryText.Format(run.OriginalLinks, run.ModifiedLinks)
            : string.Empty;
        HasReport = true;

        // The geometry block is shown only when the run actually read the geometry: a run with the
        // check switched off has no geometry numbers to report.
        HasGeometryReport = run.IncludeGeometry && summary.MatchedCount > 0;
        HasCharts = summary.DifferenceCount > 0;
        StatusChart = ComparisonChartFactory.CreateKindChart(summary);
        GeometryChart = ComparisonChartFactory.CreateGeometryChart(summary);

        Categories.Clear();
        var selectionCounts = CountSelectableRowsByCategory(run.Report.Rows);
        var rows = run.Report.Categories
            .Where(category => category.DifferenceCount > 0)
            .OrderByDescending(category => category.DifferenceCount)
            .ThenBy(category => category.CategoryName, StringComparer.Ordinal)
            .Select(category =>
            {
                var counts = selectionCounts.TryGetValue(category.CategoryName, out var value) ? value : default;
                return new CategorySummaryRowViewModel(
                    category,
                    counts.Original,
                    counts.Modified,
                    CanSelectCategory,
                    OnCategorySelectionRequested);
            });
        foreach (var row in rows) Categories.Add(row);

        UpdateEmptyState();
        SetSelectionMessage(string.Empty, false);
    }

    /// <summary>Clears the counters and the category breakdown.</summary>
    public void Clear()
    {
        _run = null;
        HasReport = false;

        OriginalCount = 0;
        ModifiedCount = 0;
        MatchedCount = 0;
        OnlyInOriginalCount = 0;
        OnlyInModifiedCount = 0;
        CodeChangedCount = 0;
        CodeAddedCount = 0;
        CodeLostCount = 0;
        GeometryChangedCount = 0;
        GeometryEqualCount = 0;
        GeometryUnavailableCount = 0;
        GeometryTotalsText = string.Empty;
        DifferenceCount = 0;
        OriginalTitle = string.Empty;
        ModifiedTitle = string.Empty;
        LinksSummary = string.Empty;
        HasLinksSummary = false;
        HasGeometryReport = false;
        HasCharts = false;
        StatusChart = ComparisonChartFactory.CreateEmpty();
        GeometryChart = ComparisonChartFactory.CreateEmpty();

        Categories.Clear();

        UpdateEmptyState();
        SetSelectionMessage(string.Empty, false);
    }

    [RelayCommand]
    private void SelectOnlyInOriginal() => Select(ComparisonRowKind.OnlyInOriginal, ComparisonModelSide.Original);

    [RelayCommand]
    private void SelectOnlyInModified() => Select(ComparisonRowKind.OnlyInModified, ComparisonModelSide.Modified);

    [RelayCommand]
    private void SelectCodeChanged(ComparisonModelSide side) => Select(ComparisonRowKind.CodeChanged, side);

    [RelayCommand]
    private void SelectCodeAdded(ComparisonModelSide side) => Select(ComparisonRowKind.CodeAdded, side);

    [RelayCommand]
    private void SelectCodeLost(ComparisonModelSide side) => Select(ComparisonRowKind.CodeLost, side);

    [RelayCommand]
    private void SelectGeometryChanged(ComparisonModelSide side) => Select(ComparisonRowKind.GeometryChanged, side);

    private void Select(ComparisonRowKind kind, ComparisonModelSide side)
    {
        if (IsBusy) return;

        if (_run is not { } run)
        {
            SetSelectionMessage(NoRunMessage, true);
            return;
        }

        var ids = CollectIds(run.Report.Rows.Where(row => row.Kind == kind), side, out var skippedLinkCount);
        SelectElements(TargetKey(run, side), ids, skippedLinkCount);
    }

    private void OnCategorySelectionRequested(CategorySummaryRowViewModel row, ComparisonModelSide side)
    {
        if (IsBusy) return;

        if (_run is not { } run)
        {
            SetSelectionMessage(NoRunMessage, true);
            return;
        }

        var categoryName = row.Category.CategoryName;
        var categoryRows = run.Report.Rows
            .Where(candidate => string.Equals(candidate.CategoryName, categoryName, StringComparison.Ordinal));
        var ids = CollectIds(categoryRows, side, out var skippedLinkCount);
        SelectElements(TargetKey(run, side), ids, skippedLinkCount);
    }

    private bool CanSelectCategory(CategorySummaryRowViewModel row, ComparisonModelSide side) =>
        !IsBusy
        && (side == ComparisonModelSide.Original ? row.OriginalSelectionCount > 0 : row.ModifiedSelectionCount > 0);

    private static string TargetKey(ComparisonRunResult run, ComparisonModelSide side) =>
        side == ComparisonModelSide.Original ? run.OriginalDocumentKey : run.ModifiedDocumentKey;

    /// <summary>
    ///     The element ids of the given side the action may select: the rows of the compared model
    ///     itself. A row of a loaded linked model is skipped — its id addresses the linked document and
    ///     cannot be selected in the compared one — and counted, so the selection message tells the
    ///     user how many rows the action left out.
    /// </summary>
    private static List<long> CollectIds(
        IEnumerable<ComparisonRow> rows,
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

    /// <summary>
    ///     The number of the reported rows of each category that belong to the compared model itself,
    ///     per side. The table keeps the report totals, but the category buttons act only on the
    ///     elements of the compared models: the id of a linked element is not addressable there.
    /// </summary>
    private static Dictionary<string, (int Original, int Modified)> CountSelectableRowsByCategory(
        IReadOnlyList<ComparisonRow> rows)
    {
        var counts = new Dictionary<string, (int Original, int Modified)>(StringComparer.Ordinal);

        foreach (var row in rows)
        {
            if (row.IsFromLink) continue;

            var hasOriginal = row.OriginalElementId is { } originalId && originalId > 0;
            var hasModified = row.ModifiedElementId is { } modifiedId && modifiedId > 0;
            if (!hasOriginal && !hasModified) continue;

            counts.TryGetValue(row.CategoryName, out var categoryCounts);
            if (hasOriginal) categoryCounts.Original++;
            if (hasModified) categoryCounts.Modified++;
            counts[row.CategoryName] = categoryCounts;
        }

        return counts;
    }

    private static string WithSkippedLinkRows(string message, int skippedLinkCount) =>
        skippedLinkCount > 0 ? $"{message}{SkippedLinkRowsPrefix}{skippedLinkCount}." : message;

    /// <summary>The totals of the geometry block under the «Геометрия изменилась» card.</summary>
    private static string FormatGeometryTotals(ComparisonSummary summary) =>
        $"Геометрия: без изменений — {summary.GeometryEqualCount} · нет данных — {summary.GeometryUnavailableCount}";

    private void SelectElements(string targetDocumentKey, IReadOnlyList<long> elementIds, int skippedLinkCount)
    {
        if (elementIds.Count == 0)
        {
            SetSelectionMessage(skippedLinkCount > 0 ? LinkedElementsOnlyMessage : NoElementsMessage, true);
            return;
        }

        if (elementIds.Count > ModelComparerConstants.MaxSelectInRevitCount)
        {
            SetSelectionMessage(
                $"Выделение ограничено {ModelComparerConstants.MaxSelectInRevitCount} элементами, отобрано {elementIds.Count}. Сузьте выбор фильтрами на вкладке «Результаты».",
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
        IsEmpty = Categories.Count == 0;
        EmptyMessage = HasReport ? NoDifferencesMessage : NoRunMessage;
    }

    private void SetSelectionMessage(string message, bool isError)
    {
        SelectionMessage = message;
        IsSelectionError = isError;
    }

    partial void OnLinksSummaryChanged(string value) => HasLinksSummary = value.Length > 0;

    partial void OnIsBusyChanged(bool value)
    {
        foreach (var row in Categories) row.NotifySelectionCanExecuteChanged();
    }
}
