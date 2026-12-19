namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     The counters of one category, shown by the dashboard's category breakdown. The counts cover
///     every element of the category in both snapshots, not only the reported differences. A matched
///     pair whose categories differ is counted in the new side's category.
/// </summary>
public sealed class CategoryComparison
{
    /// <summary>Creates the counters of one category.</summary>
    public CategoryComparison(
        string categoryName,
        int originalCount,
        int modifiedCount,
        int matchedCount,
        int onlyInOriginalCount,
        int onlyInModifiedCount,
        int codeChangedCount,
        int codeAddedCount,
        int codeLostCount,
        int geometryChangedCount)
    {
        CategoryName = categoryName;
        OriginalCount = originalCount;
        ModifiedCount = modifiedCount;
        MatchedCount = matchedCount;
        OnlyInOriginalCount = onlyInOriginalCount;
        OnlyInModifiedCount = onlyInModifiedCount;
        CodeChangedCount = codeChangedCount;
        CodeAddedCount = codeAddedCount;
        CodeLostCount = codeLostCount;
        GeometryChangedCount = geometryChangedCount;
    }

    /// <summary>The category name.</summary>
    public string CategoryName { get; }

    /// <summary>The number of elements of the category in the old model.</summary>
    public int OriginalCount { get; }

    /// <summary>The number of elements of the category in the new model.</summary>
    public int ModifiedCount { get; }

    /// <summary>The number of matched pairs counted in this category (the new side's category).</summary>
    public int MatchedCount { get; }

    /// <summary>The number of elements of the category that exist in the old model only.</summary>
    public int OnlyInOriginalCount { get; }

    /// <summary>The number of elements of the category that exist in the new model only.</summary>
    public int OnlyInModifiedCount { get; }

    /// <summary>The number of matched pairs of the category whose code changed.</summary>
    public int CodeChangedCount { get; }

    /// <summary>The number of matched pairs of the category whose code appeared in the new model.</summary>
    public int CodeAddedCount { get; }

    /// <summary>The number of matched pairs of the category whose code disappeared in the new model.</summary>
    public int CodeLostCount { get; }

    /// <summary>The number of matched pairs of the category whose geometry changed.</summary>
    public int GeometryChangedCount { get; }

    /// <summary>The number of reported differences of the category.</summary>
    public int DifferenceCount =>
        OnlyInOriginalCount + OnlyInModifiedCount + CodeChangedCount + CodeAddedCount + CodeLostCount
        + GeometryChangedCount;
}
