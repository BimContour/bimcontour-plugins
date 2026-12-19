using System;
using System.Collections.Generic;

namespace BimContour.Revit.SmartContour.Core.Results;

/// <summary>
///     The finished run of either contour tool: the table rows, the one-line summary and the counters
///     of the document scan. The rows are plain data and cross the Revit boundary freely.
/// </summary>
public sealed class ContourRunResult
{
    /// <summary>Creates a run result.</summary>
    public ContourRunResult(
        ContourMode mode,
        IReadOnlyList<ContourRow> rows,
        string summary,
        bool hasProblems,
        int elementCount,
        int roomCount,
        int vertexCount,
        double areaSquareMeters,
        int unclosedSideCount,
        int duplicatesDropped)
    {
        Mode = mode;
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        Summary = summary ?? throw new ArgumentNullException(nameof(summary));
        HasProblems = hasProblems;
        ElementCount = elementCount;
        RoomCount = roomCount;
        VertexCount = vertexCount;
        AreaSquareMeters = areaSquareMeters;
        UnclosedSideCount = unclosedSideCount;
        DuplicatesDropped = duplicatesDropped;
    }

    /// <summary>The tool that produced the result.</summary>
    public ContourMode Mode { get; }

    /// <summary>The table rows.</summary>
    public IReadOnlyList<ContourRow> Rows { get; }

    /// <summary>The one-line summary shown above the table.</summary>
    public string Summary { get; }

    /// <summary>True when the run could not build a contour.</summary>
    public bool HasProblems { get; }

    /// <summary>The number of source model elements (content elements or floors).</summary>
    public int ElementCount { get; }

    /// <summary>The number of room footprints included in the crop.</summary>
    public int RoomCount { get; }

    /// <summary>The number of contour vertices.</summary>
    public int VertexCount { get; }

    /// <summary>The contour area, square metres.</summary>
    public double AreaSquareMeters { get; }

    /// <summary>The number of sides left outside every closed walk (union only).</summary>
    public int UnclosedSideCount { get; }

    /// <summary>The number of coincident sub-edges dropped (union only).</summary>
    public int DuplicatesDropped { get; }

    /// <summary>The Russian label of the mode.</summary>
    public string ModeLabel => ContourText.ModeLabel(Mode);

    /// <summary>A result without a contour, with the explanation in the summary.</summary>
    public static ContourRunResult Empty(ContourMode mode, string summary) =>
        new(mode, Array.Empty<ContourRow>(), summary, true, 0, 0, 0, 0.0, 0, 0);
}
