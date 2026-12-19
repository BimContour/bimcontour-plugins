using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     Which of the two compared models an action targets.
/// </summary>
public enum ComparisonModelSide
{
    /// <summary>The old model: the one the report calls «старая».</summary>
    Original,

    /// <summary>The new model: the one the report calls «новая».</summary>
    Modified
}

/// <summary>
///     One row of the dashboard's «Расхождения по категориям» table: the counters of the category
///     and the buttons that select its differing elements in the old or the new model.
/// </summary>
public sealed class CategorySummaryRowViewModel
{
    private readonly Func<CategorySummaryRowViewModel, ComparisonModelSide, bool> _canSelect;
    private readonly Action<CategorySummaryRowViewModel, ComparisonModelSide> _select;

    /// <summary>Creates the row of one category.</summary>
    /// <param name="category">The category counters of the comparison report.</param>
    /// <param name="originalSelectionCount">
    ///     The number of the category's reported elements that exist in the old model and belong to the
    ///     compared model itself; the table shows the report totals, but only these elements can be
    ///     selected in Revit.
    /// </param>
    /// <param name="modifiedSelectionCount">
    ///     The number of the category's reported elements that exist in the new model and belong to the
    ///     compared model itself; same as <paramref name="originalSelectionCount" /> for the new side.
    /// </param>
    /// <param name="canSelect">
    ///     Whether the row may select its elements in the given model; queried by the buttons so they
    ///     are disabled while the dashboard is busy or a side holds no elements.
    /// </param>
    /// <param name="select">Selects the row's elements in the given model.</param>
    public CategorySummaryRowViewModel(
        CategoryComparison category,
        int originalSelectionCount,
        int modifiedSelectionCount,
        Func<CategorySummaryRowViewModel, ComparisonModelSide, bool> canSelect,
        Action<CategorySummaryRowViewModel, ComparisonModelSide> select)
    {
        Category = category ?? throw new ArgumentNullException(nameof(category));
        OriginalSelectionCount = originalSelectionCount;
        ModifiedSelectionCount = modifiedSelectionCount;
        _canSelect = canSelect ?? throw new ArgumentNullException(nameof(canSelect));
        _select = select ?? throw new ArgumentNullException(nameof(select));

        SelectInOriginalCommand = new RelayCommand(SelectInOriginal, CanSelectInOriginal);
        SelectInNewCommand = new RelayCommand(SelectInNew, CanSelectInNew);
    }

    /// <summary>The category counters of the comparison report.</summary>
    public CategoryComparison Category { get; }

    /// <summary>The category name; an empty name is shown as «(без категории)».</summary>
    public string CategoryName =>
        string.IsNullOrWhiteSpace(Category.CategoryName) ? ResultRowViewModel.NoCategoryLabel : Category.CategoryName;

    /// <summary>The number of elements of the category that exist in the old model only.</summary>
    public int OnlyInOriginalCount => Category.OnlyInOriginalCount;

    /// <summary>The number of elements of the category that exist in the new model only.</summary>
    public int OnlyInModifiedCount => Category.OnlyInModifiedCount;

    /// <summary>The number of matched pairs of the category whose code changed.</summary>
    public int CodeChangedCount => Category.CodeChangedCount;

    /// <summary>The number of matched pairs of the category whose code appeared in the new model.</summary>
    public int CodeAddedCount => Category.CodeAddedCount;

    /// <summary>The number of matched pairs of the category whose code disappeared in the new model.</summary>
    public int CodeLostCount => Category.CodeLostCount;

    /// <summary>The number of matched pairs of the category whose geometry changed.</summary>
    public int GeometryChangedCount => Category.GeometryChangedCount;

    /// <summary>The number of reported differences of the category.</summary>
    public int DifferenceCount => Category.DifferenceCount;

    /// <summary>
    ///     The number of the category's reported elements that exist in the old model and belong to the
    ///     compared model itself: the elements of the loaded linked models cannot be selected in Revit.
    /// </summary>
    public int OriginalSelectionCount { get; }

    /// <summary>
    ///     The number of the category's reported elements that exist in the new model and belong to the
    ///     compared model itself: the elements of the loaded linked models cannot be selected in Revit.
    /// </summary>
    public int ModifiedSelectionCount { get; }

    /// <summary>Selects the category's differing elements in the old model.</summary>
    public IRelayCommand SelectInOriginalCommand { get; }

    /// <summary>Selects the category's differing elements in the new model.</summary>
    public IRelayCommand SelectInNewCommand { get; }

    /// <summary>Re-queries whether the two selection buttons can run (the dashboard busy state changed).</summary>
    public void NotifySelectionCanExecuteChanged()
    {
        SelectInOriginalCommand.NotifyCanExecuteChanged();
        SelectInNewCommand.NotifyCanExecuteChanged();
    }

    private void SelectInOriginal() => _select(this, ComparisonModelSide.Original);

    private void SelectInNew() => _select(this, ComparisonModelSide.Modified);

    private bool CanSelectInOriginal() => _canSelect(this, ComparisonModelSide.Original);

    private bool CanSelectInNew() => _canSelect(this, ComparisonModelSide.Modified);
}
