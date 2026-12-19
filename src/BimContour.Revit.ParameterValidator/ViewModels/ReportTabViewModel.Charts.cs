using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using BimContour.Revit.ParameterValidator.Core.Validation;
using CommunityToolkit.Mvvm.ComponentModel;
using OxyPlot;
using OxyPlot.Series;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     The diagrams and the chart filter of the «Отчёт» tab. One filter is active at a time: a
///     status, a category or the «Остальные» aggregate; a repeated click on the same sector clears
///     it. The filter is applied by narrowing the table's source collection, so the header filters
///     of the shared controller keep working over the filtered rows. The pies filter each other:
///     a selected status shows the category distribution within it and vice versa.
/// </summary>
public sealed partial class ReportTabViewModel
{
    private const int TopCategoryCount = 8;
    private const string AllCategoriesOption = "Все категории";
    private const string OtherCategoriesOption = "Остальные";

    private static readonly ValidationStatus[] StatusOrder =
    {
        ValidationStatus.Ok,
        ValidationStatus.MissingRequired,
        ValidationStatus.InvalidValue,
        ValidationStatus.MissingCode,
        ValidationStatus.InvalidCode,
        ValidationStatus.NotParticipating
    };

    private readonly List<ChartSlice> _statusSlices = new();
    private readonly List<ChartSlice> _categorySlices = new();
    private readonly HashSet<string> _topCategories = new(StringComparer.Ordinal);

    private ValidationStatus? _statusFilter;
    private string? _categoryFilter;
    private bool _otherCategoriesFilter;
    private bool _syncingCategoryOption;

    // The chart filter's row sets, precomputed once per run: a sector click must not rescan a
    // six-digit row table and rebuild its view for nothing. The «Остальные» set is defined by the
    // run's top categories, so its per-status counts are precomputed with it — the pies reuse them
    // when the other dimension's filter is active.
    private readonly Dictionary<ValidationStatus, List<ResultRowViewModel>> _rowsByStatus = new();
    private readonly Dictionary<string, List<ResultRowViewModel>> _rowsByCategory = new(StringComparer.Ordinal);
    private readonly Dictionary<ValidationStatus, int> _otherStatusCounts = new();
    private IReadOnlyList<ResultRowViewModel> _otherCategoryRows = Array.Empty<ResultRowViewModel>();

    [ObservableProperty] private PlotModel _statusChart = CreateEmptyChart();
    [ObservableProperty] private PlotModel _categoryChart = CreateEmptyChart();
    [ObservableProperty] private string _selectedCategoryOption = AllCategoriesOption;

    /// <summary>The category filter options of the combo: every category plus «Все» and «Остальные».</summary>
    public ObservableCollection<string> CategoryFilterOptions { get; } = new();

    /// <summary>
    ///     Applies or clears the status filter behind the clicked status sector. Only one filter is
    ///     active at a time: a category filter is dropped.
    /// </summary>
    public void ToggleStatusSlice(int index)
    {
        if (index < 0 || index >= _statusSlices.Count) return;

        var status = _statusSlices[index].Status;
        if (status is null) return;

        _statusFilter = _statusFilter == status ? null : status;
        _categoryFilter = null;
        _otherCategoriesFilter = false;
        SyncCategoryOption(AllCategoriesOption);
        OnChartFilterChanged();
    }

    /// <summary>
    ///     Applies or clears the category filter behind the clicked category sector. The
    ///     «Остальные» sector filters to every category outside the top of the pie.
    /// </summary>
    public void ToggleCategorySlice(int index)
    {
        if (index < 0 || index >= _categorySlices.Count) return;

        var slice = _categorySlices[index];
        _statusFilter = null;

        if (slice.IsOther)
        {
            _categoryFilter = null;
            _otherCategoriesFilter = !_otherCategoriesFilter;
        }
        else
        {
            _categoryFilter = string.Equals(_categoryFilter, slice.Category, StringComparison.Ordinal)
                ? null
                : slice.Category;
            _otherCategoriesFilter = false;
        }

        SyncCategoryOption(
            _otherCategoriesFilter ? OtherCategoriesOption : _categoryFilter ?? AllCategoriesOption);
        OnChartFilterChanged();
    }

    /// <summary>
    ///     Clears the chart filter entirely and resets the diagrams: a click on an empty area of the
    ///     window (or on the empty part of a plot) shows every element again and lowers the exploded
    ///     sector.
    /// </summary>
    public void ClearChartFilters()
    {
        ResetChartFilterState();
        SyncCategoryOption(AllCategoriesOption);
        OnChartFilterChanged();
    }

    partial void OnSelectedCategoryOptionChanged(string value)
    {
        if (_syncingCategoryOption) return;

        // The combo is the same dimension as the category pie: choosing an option applies the
        // corresponding filter, dropping the status one.
        _statusFilter = null;
        if (string.Equals(value, AllCategoriesOption, StringComparison.Ordinal))
        {
            _categoryFilter = null;
            _otherCategoriesFilter = false;
        }
        else if (string.Equals(value, OtherCategoriesOption, StringComparison.Ordinal))
        {
            _categoryFilter = null;
            _otherCategoriesFilter = true;
        }
        else
        {
            _categoryFilter = value;
            _otherCategoriesFilter = false;
        }

        OnChartFilterChanged();
    }

    private void SyncCategoryOption(string option)
    {
        _syncingCategoryOption = true;
        SelectedCategoryOption = option;
        _syncingCategoryOption = false;
    }

    private void ResetChartFilterState()
    {
        _statusFilter = null;
        _categoryFilter = null;
        _otherCategoriesFilter = false;
    }

    private void OnChartFilterChanged()
    {
        RebuildVisibleRows();
        UpdateGrouping();
        UpdateEmptyState();
        RebuildCharts();
    }

    /// <summary>
    ///     Rebuilds the chart filter's row sets from the last run's rows and the per-status counts of
    ///     the «Остальные» aggregate. The sets reuse the row instances of
    ///     <see cref="ResultsTableViewModel{TRow}.AllRows" />, so a lookup returns the exact rows the
    ///     table renders.
    /// </summary>
    private void BuildChartFilterIndex()
    {
        _rowsByStatus.Clear();
        _rowsByCategory.Clear();
        _otherStatusCounts.Clear();

        var others = new List<ResultRowViewModel>();
        foreach (var row in AllRows)
        {
            if (!_rowsByStatus.TryGetValue(row.Status, out var statusRows))
            {
                statusRows = new List<ResultRowViewModel>();
                _rowsByStatus.Add(row.Status, statusRows);
            }

            statusRows.Add(row);

            if (!_rowsByCategory.TryGetValue(row.CategoryDisplay, out var categoryRows))
            {
                categoryRows = new List<ResultRowViewModel>();
                _rowsByCategory.Add(row.CategoryDisplay, categoryRows);
            }

            categoryRows.Add(row);

            if (!_topCategories.Contains(row.CategoryDisplay))
            {
                others.Add(row);
                _otherStatusCounts[row.Status] = _otherStatusCounts.TryGetValue(row.Status, out var count)
                    ? count + 1
                    : 1;
            }
        }

        _otherCategoryRows = others;
    }

    /// <summary>Rebuilds the category combo options from the run's categories.</summary>
    private void RebuildCategoryFilterOptions()
    {
        CategoryFilterOptions.Clear();
        CategoryFilterOptions.Add(AllCategoriesOption);

        if (_summary is not null)
        {
            var categories = _summary.Categories.Where(category => category.Total > 0).ToList();
            foreach (var category in categories.Take(TopCategoryCount))
                CategoryFilterOptions.Add(ResultRowViewModel.CategoryLabel(category.CategoryName));

            if (categories.Skip(TopCategoryCount).Sum(category => category.Total) > 0)
                CategoryFilterOptions.Add(OtherCategoriesOption);
        }

        SyncCategoryOption(AllCategoriesOption);
    }

    private void RebuildVisibleRows()
    {
        IReadOnlyList<ResultRowViewModel> rows = _statusFilter is { } status
            ? LookupRows(_rowsByStatus, status)
            : _otherCategoriesFilter
                ? _otherCategoryRows
                : _categoryFilter is { } category
                    ? LookupRows(_rowsByCategory, category)
                    : AllRows;

        _visibleRowsSource.ReplaceAll(rows);
    }

    private static IReadOnlyList<ResultRowViewModel> LookupRows<TKey>(
        IReadOnlyDictionary<TKey, List<ResultRowViewModel>> index, TKey key)
        where TKey : notnull
        => index.TryGetValue(key, out var rows) ? rows : Array.Empty<ResultRowViewModel>();

    private void RebuildCharts()
    {
        StatusChart = BuildStatusChart();
        CategoryChart = BuildCategoryChart();
    }

    /// <summary>The count of one status under the active category filter, or the run's total.</summary>
    private int StatusCount(ValidationStatus status)
    {
        if (_summary is null) return 0;

        if (_otherCategoriesFilter)
            return _otherStatusCounts.TryGetValue(status, out var otherCount) ? otherCount : 0;

        if (_categoryFilter is { } category)
        {
            var summary = _summary.Categories.FirstOrDefault(candidate =>
                string.Equals(ResultRowViewModel.CategoryLabel(candidate.CategoryName), category, StringComparison.Ordinal));
            return summary is not null && summary.StatusCounts.TryGetValue(status, out var categoryCount)
                ? categoryCount
                : 0;
        }

        return _summary.StatusCounts.TryGetValue(status, out var total) ? total : 0;
    }

    /// <summary>The count of one category under the active status filter, or the run's total.</summary>
    private int CategoryCount(CategorySummary category)
    {
        if (_statusFilter is not { } status) return category.Total;

        return category.StatusCounts.TryGetValue(status, out var count) ? count : 0;
    }

    private PlotModel BuildStatusChart()
    {
        var model = CreateChart();
        var series = CreatePieSeries();
        _statusSlices.Clear();

        foreach (var status in StatusOrder)
        {
            var count = StatusCount(status);
            if (count <= 0) continue;

            _statusSlices.Add(new ChartSlice(status, null, false));
            series.Slices.Add(new PieSlice(ElementStatusLabel.For(status), count)
            {
                Fill = ChartColors.ForStatus(status),
                IsExploded = _statusFilter == status
            });
        }

        model.Series.Add(series);
        return model;
    }

    /// <summary>
    ///     The category pie always shows the same top categories of the run (by total), so the
    ///     «Остальные» aggregate matches the precomputed filter set; under a status filter the
    ///     slices carry the categories' counts within that status, zero-count categories drop out.
    /// </summary>
    private PlotModel BuildCategoryChart()
    {
        var model = CreateChart();
        var series = CreatePieSeries();
        _categorySlices.Clear();
        _topCategories.Clear();

        if (_summary is not null)
        {
            var categories = _summary.Categories.Where(category => category.Total > 0).ToList();
            AddCategorySlices(series, categories.Take(TopCategoryCount).ToList());

            var rest = categories.Skip(TopCategoryCount).Sum(CategoryCount);
            if (rest > 0)
            {
                _categorySlices.Add(new ChartSlice(null, null, true));
                series.Slices.Add(new PieSlice(OtherCategoriesOption, rest)
                {
                    Fill = ChartColors.OtherCategory,
                    IsExploded = _otherCategoriesFilter
                });
            }
        }

        model.Series.Add(series);
        return model;
    }

    private void AddCategorySlices(PieSeries series, IReadOnlyList<CategorySummary> categories)
    {
        for (var i = 0; i < categories.Count; i++)
        {
            var count = CategoryCount(categories[i]);
            if (count <= 0) continue;

            var label = ResultRowViewModel.CategoryLabel(categories[i].CategoryName);
            _topCategories.Add(label);
            _categorySlices.Add(new ChartSlice(null, label, false));
            series.Slices.Add(new PieSlice(label, count)
            {
                Fill = ChartColors.ForCategory(i),
                IsExploded = string.Equals(_categoryFilter, label, StringComparison.Ordinal)
            });
        }
    }

    private static PieSeries CreatePieSeries() => new()
    {
        StartAngle = -90,
        AngleSpan = 360,
        Diameter = 0.55,
        Stroke = OxyColors.Transparent,
        StrokeThickness = 0,
        InsideLabelFormat = null,
        OutsideLabelFormat = "{1}: {0:0}",
        TickRadialLength = 6,
        TickHorizontalLength = 8,
        TickLabelDistance = 2,
        ExplodedDistance = 0.08,
        FontSize = 10
    };

    private static PlotModel CreateChart() => new()
    {
        Background = OxyColors.Transparent,
        TextColor = ChartColors.Label,
        IsLegendVisible = false
    };

    private static PlotModel CreateEmptyChart() => CreateChart();

    /// <summary>
    ///     The mapping of a rendered sector back to the filter it applies: a status, a category
    ///     display label, or the aggregate of the categories outside the top of the pie.
    /// </summary>
    private sealed record ChartSlice(ValidationStatus? Status, string? Category, bool IsOther);
}
