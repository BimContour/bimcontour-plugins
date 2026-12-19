using System;
using System.Collections.Generic;

namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>
///     The result of assembling the selected wall axes into contours: the closed loops, the open chains
///     and the problems that prevented every wall from becoming a contour.
/// </summary>
public sealed class ContourAnalysis
{
    /// <summary>Creates the analysis result.</summary>
    /// <param name="closedLoops">The assembled closed contours.</param>
    /// <param name="openChains">The chains with free ends.</param>
    /// <param name="issues">The problems of the build.</param>
    public ContourAnalysis(
        IReadOnlyList<ContourLoop> closedLoops,
        IReadOnlyList<ContourChain> openChains,
        IReadOnlyList<ContourIssue> issues)
    {
        ClosedLoops = closedLoops ?? throw new ArgumentNullException(nameof(closedLoops));
        OpenChains = openChains ?? throw new ArgumentNullException(nameof(openChains));
        Issues = issues ?? throw new ArgumentNullException(nameof(issues));

        var count = 0;
        foreach (var loop in closedLoops) count += loop.Count;
        foreach (var chain in openChains) count += chain.Segments.Count;
        SegmentCount = count;
    }

    /// <summary>The assembled closed contours; the interior of each one is to the left.</summary>
    public IReadOnlyList<ContourLoop> ClosedLoops { get; }

    /// <summary>The chains of walls with at least one free end.</summary>
    public IReadOnlyList<ContourChain> OpenChains { get; }

    /// <summary>The problems of the build.</summary>
    public IReadOnlyList<ContourIssue> Issues { get; }

    /// <summary>The number of wall segments that joined a closed loop or an open chain.</summary>
    public int SegmentCount { get; }

    /// <summary>True when at least one closed contour was assembled.</summary>
    public bool HasClosedLoops => ClosedLoops.Count > 0;

    /// <summary>True when at least one wall did not become a part of a closed contour.</summary>
    public bool HasProblems => OpenChains.Count > 0 || Issues.Count > 0;
}
