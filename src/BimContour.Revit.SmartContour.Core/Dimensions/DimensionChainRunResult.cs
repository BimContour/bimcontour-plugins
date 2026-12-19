using System;
using System.Collections.Generic;

namespace BimContour.Revit.SmartContour.Core.Dimensions;

/// <summary>
///     The finished dimension chain run: the chain rows, the one-line summary and the counters.
/// </summary>
public sealed class DimensionChainRunResult
{
    /// <summary>Creates a run result.</summary>
    public DimensionChainRunResult(
        IReadOnlyList<DimensionChainRow> rows,
        string summary,
        int createdCount,
        int skippedCount)
    {
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        Summary = summary ?? throw new ArgumentNullException(nameof(summary));
        CreatedCount = createdCount;
        SkippedCount = skippedCount;
    }

    /// <summary>The table rows.</summary>
    public IReadOnlyList<DimensionChainRow> Rows { get; }

    /// <summary>The one-line summary above the table.</summary>
    public string Summary { get; }

    /// <summary>The number of created dimensions.</summary>
    public int CreatedCount { get; }

    /// <summary>The number of skipped chains.</summary>
    public int SkippedCount { get; }

    /// <summary>True when no dimension was created.</summary>
    public bool HasProblems => CreatedCount == 0;

    /// <summary>A result without chains, with the explanation in the summary.</summary>
    public static DimensionChainRunResult Empty(string summary) =>
        new(Array.Empty<DimensionChainRow>(), summary, 0, 0);
}
