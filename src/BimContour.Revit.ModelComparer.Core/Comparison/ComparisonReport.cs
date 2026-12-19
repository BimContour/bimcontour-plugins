using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     The outcome of one comparison run: the reported differences, the run counters, the
///     per-category breakdown for the dashboard and every matched element pair.
/// </summary>
public sealed class ComparisonReport
{
    /// <summary>An empty run: nothing compared, nothing found.</summary>
    public static ComparisonReport Empty { get; } = new(
        Array.Empty<ComparisonRow>(),
        ComparisonSummary.Empty,
        Array.Empty<CategoryComparison>(),
        Array.Empty<MatchedElementPair>());

    /// <summary>Creates a report.</summary>
    /// <param name="rows">The reported differences in the display order.</param>
    /// <param name="summary">The run counters.</param>
    /// <param name="categories">The per-category counters, sorted by category name.</param>
    /// <param name="matchedPairs">
    ///     Every matched element pair in the display order: source key, category, family, type, name
    ///     and unique id (ordinal).
    /// </param>
    /// <exception cref="ArgumentNullException">A collection is <see langword="null" />.</exception>
    public ComparisonReport(
        IReadOnlyList<ComparisonRow> rows,
        ComparisonSummary summary,
        IReadOnlyList<CategoryComparison> categories,
        IReadOnlyList<MatchedElementPair> matchedPairs)
    {
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        Summary = summary ?? throw new ArgumentNullException(nameof(summary));
        Categories = categories ?? throw new ArgumentNullException(nameof(categories));
        MatchedPairs = matchedPairs ?? throw new ArgumentNullException(nameof(matchedPairs));
    }

    /// <summary>The reported differences in the display order.</summary>
    public IReadOnlyList<ComparisonRow> Rows { get; }

    /// <summary>The run counters.</summary>
    public ComparisonSummary Summary { get; }

    /// <summary>The per-category counters, sorted by category name.</summary>
    public IReadOnlyList<CategoryComparison> Categories { get; }

    /// <summary>
    ///     Every matched element pair, including the pairs whose code is equal; sorted by source key,
    ///     category, family, type, name and unique id (ordinal). The display fields are the new
    ///     model's ones.
    /// </summary>
    public IReadOnlyList<MatchedElementPair> MatchedPairs { get; }
}
