using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Contours;

/// <summary>The role of a merged contour line in the result.</summary>
public enum ContourGroupKind
{
    /// <summary>A line of the outer perimeter.</summary>
    Perimeter,

    /// <summary>A line of an opening (an inner loop of the union).</summary>
    Hole,

    /// <summary>A covered source edge inside the union; not part of the perimeter.</summary>
    InnerEdge
}

/// <summary>
///     A continuous contour line: the merged start and end points plus the source sides it consists
///     of. After collinear merging a group is one straight line, so its length is the distance
///     between the endpoints.
/// </summary>
public sealed class ContourGroup
{
    /// <summary>Creates a group.</summary>
    public ContourGroup(
        PlanPoint start,
        PlanPoint end,
        IReadOnlyList<ContourSide> sides,
        ContourGroupKind kind,
        int walkIndex)
    {
        Start = start;
        End = end;
        Sides = sides;
        Kind = kind;
        WalkIndex = walkIndex;
    }

    /// <summary>Start of the merged line, feet.</summary>
    public PlanPoint Start { get; }

    /// <summary>End of the merged line, feet.</summary>
    public PlanPoint End { get; }

    /// <summary>The source sides, directed from <see cref="Start" /> to <see cref="End" />.</summary>
    public IReadOnlyList<ContourSide> Sides { get; }

    /// <summary>The role of the line.</summary>
    public ContourGroupKind Kind { get; }

    /// <summary>The index of the walk the group belongs to; -1 for an inner edge chain.</summary>
    public int WalkIndex { get; }

    /// <summary>The merged line length, feet.</summary>
    public double Length => Start.DistanceTo(End);
}
