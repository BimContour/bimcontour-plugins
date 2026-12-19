using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Dimensions;

/// <summary>
///     A planned dimension chain: the source sides, the ticks on the offset line, the line ends and
///     the outermost contour point the line was offset from. Coordinates are in plan feet.
/// </summary>
public sealed class DimensionChainPlan
{
    /// <summary>Creates a plan.</summary>
    public DimensionChainPlan(
        IReadOnlyList<int> sideIndices,
        List<DimensionChainPoint> points,
        PlanPoint highestPoint)
    {
        SideIndices = sideIndices;
        Points = points;
        HighestPoint = highestPoint;
        LineStart = points[0].Point;
        LineEnd = points[points.Count - 1].Point;
    }

    /// <summary>The indices of the input sides that entered the chain, without repeats.</summary>
    public IReadOnlyList<int> SideIndices { get; }

    /// <summary>The ticks along the offset line, first and last are the line ends.</summary>
    public List<DimensionChainPoint> Points { get; }

    /// <summary>The line start, plan feet.</summary>
    public PlanPoint LineStart { get; set; }

    /// <summary>The line end, plan feet.</summary>
    public PlanPoint LineEnd { get; set; }

    /// <summary>The outermost contour point (the maximum local Y of the chain).</summary>
    public PlanPoint HighestPoint { get; }
}
