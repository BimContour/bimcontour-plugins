namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     The counters of one comparison run. The six difference counters are the report rows; the code
///     and geometry counters describe the matched pairs, so the code dimension and the geometry
///     dimension overlap: a pair with both a changed code and a changed geometry is counted in both.
/// </summary>
public sealed class ComparisonSummary
{
    /// <summary>An empty run: nothing compared, nothing found.</summary>
    public static ComparisonSummary Empty { get; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    /// <summary>Creates the counters of one run.</summary>
    public ComparisonSummary(
        int originalElementCount,
        int modifiedElementCount,
        int matchedCount,
        int onlyInOriginalCount,
        int onlyInModifiedCount,
        int codeChangedCount,
        int codeAddedCount,
        int codeLostCount,
        int codeEqualCount,
        int geometryChangedCount,
        int geometryEqualCount,
        int geometryUnavailableCount)
    {
        OriginalElementCount = originalElementCount;
        ModifiedElementCount = modifiedElementCount;
        MatchedCount = matchedCount;
        OnlyInOriginalCount = onlyInOriginalCount;
        OnlyInModifiedCount = onlyInModifiedCount;
        CodeChangedCount = codeChangedCount;
        CodeAddedCount = codeAddedCount;
        CodeLostCount = codeLostCount;
        CodeEqualCount = codeEqualCount;
        GeometryChangedCount = geometryChangedCount;
        GeometryEqualCount = geometryEqualCount;
        GeometryUnavailableCount = geometryUnavailableCount;
    }

    /// <summary>The number of elements read from the old model.</summary>
    public int OriginalElementCount { get; }

    /// <summary>The number of elements read from the new model.</summary>
    public int ModifiedElementCount { get; }

    /// <summary>The number of element pairs found by the source-scoped unique id.</summary>
    public int MatchedCount { get; }

    /// <summary>The number of elements that exist in the old model only.</summary>
    public int OnlyInOriginalCount { get; }

    /// <summary>The number of elements that exist in the new model only.</summary>
    public int OnlyInModifiedCount { get; }

    /// <summary>The number of matched pairs whose code changed.</summary>
    public int CodeChangedCount { get; }

    /// <summary>The number of matched pairs whose code appeared in the new model.</summary>
    public int CodeAddedCount { get; }

    /// <summary>The number of matched pairs whose code disappeared in the new model.</summary>
    public int CodeLostCount { get; }

    /// <summary>The number of matched pairs whose code is equal (including both empty).</summary>
    public int CodeEqualCount { get; }

    /// <summary>
    ///     The number of matched pairs whose geometry changed: the bounds differ by more than the
    ///     linear tolerance or the volume differs by more than the relative one.
    /// </summary>
    public int GeometryChangedCount { get; }

    /// <summary>The number of matched pairs whose geometry is equal within the tolerance.</summary>
    public int GeometryEqualCount { get; }

    /// <summary>
    ///     The number of matched pairs whose geometry could not be compared: the fingerprint of a side
    ///     is missing — the geometry was not read or could not be read.
    /// </summary>
    public int GeometryUnavailableCount { get; }

    /// <summary>The number of report rows: every reported difference, geometry rows included.</summary>
    public int DifferenceCount =>
        OnlyInOriginalCount + OnlyInModifiedCount + CodeChangedCount + CodeAddedCount + CodeLostCount
        + GeometryChangedCount;
}
