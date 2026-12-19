using System;
using System.Collections.Generic;
using BimContour.Revit.SmartMarks.Core.Placement;

namespace BimContour.Revit.SmartMarks.Core.Results;

/// <summary>
///     The outcome of one planning run: every room's placement, the table rows and the one-line summary.
/// </summary>
public sealed class TagLayoutResult
{
    /// <summary>Creates a result.</summary>
    public TagLayoutResult(
        IReadOnlyList<TagPlacement> placements,
        IReadOnlyList<TagPlacementRow> rows,
        string summary,
        int freeCount,
        int outsideCount,
        int neighborCount,
        int overlapCount,
        int skippedCount)
    {
        Placements = placements ?? throw new ArgumentNullException(nameof(placements));
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        Summary = summary ?? string.Empty;
        FreeCount = freeCount;
        OutsideCount = outsideCount;
        NeighborCount = neighborCount;
        OverlapCount = overlapCount;
        SkippedCount = skippedCount;
    }

    /// <summary>The planned placements in the input room order.</summary>
    public IReadOnlyList<TagPlacement> Placements { get; }

    /// <summary>The table rows in the input room order.</summary>
    public IReadOnlyList<TagPlacementRow> Rows { get; }

    /// <summary>The run summary.</summary>
    public string Summary { get; }

    /// <summary>Tags placed free inside their room.</summary>
    public int FreeCount { get; }

    /// <summary>Tags placed outside their room with or without a leader.</summary>
    public int OutsideCount { get; }

    /// <summary>Tags moved to a neighbouring room with a leader.</summary>
    public int NeighborCount { get; }

    /// <summary>Tags left with residual overlaps.</summary>
    public int OverlapCount { get; }

    /// <summary>Tags that could not be placed.</summary>
    public int SkippedCount { get; }

    /// <summary>True when at least one tag still overlaps an element or was not placed.</summary>
    public bool HasProblems => OverlapCount > 0 || SkippedCount > 0;
}
