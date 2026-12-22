using System.Collections.Generic;

namespace BimContour.Revit.CurtainWallRounding.Models;

/// <summary>The curtain walls captured by a scan and the selection counters behind them.</summary>
public sealed class RoundingScanResult
{
    /// <summary>Creates the scan result.</summary>
    /// <param name="rows">The rows of the plan, ordered by element id.</param>
    /// <param name="selectedCount">How many elements were selected when the scope was the selection.</param>
    /// <param name="ignoredSelectionCount">How many selected elements were not curtain walls.</param>
    public RoundingScanResult(IReadOnlyList<RoundingRow> rows, int selectedCount, int ignoredSelectionCount)
    {
        Rows = rows;
        SelectedCount = selectedCount;
        IgnoredSelectionCount = ignoredSelectionCount;
    }

    /// <summary>The rows of the plan, ordered by element id.</summary>
    public IReadOnlyList<RoundingRow> Rows { get; }

    /// <summary>How many elements were selected when the scope was the selection; zero for the whole document.</summary>
    public int SelectedCount { get; }

    /// <summary>How many selected elements were not curtain walls.</summary>
    public int IgnoredSelectionCount { get; }
}
