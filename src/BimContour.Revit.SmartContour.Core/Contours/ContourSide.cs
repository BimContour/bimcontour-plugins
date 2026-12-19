using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Contours;

/// <summary>
///     One oriented side of a contour: a piece of a source edge with its owner and a sub-edge index.
///     The side is mutable because stitching reverses it when it meets the chain by its end; the
///     records are created fresh for every run, so the mutation never leaks into a cached model.
/// </summary>
public sealed class ContourSide
{
    /// <summary>Creates a side.</summary>
    public ContourSide(long ownerId, int sideIndex, int subIndex, PlanPoint start, PlanPoint end)
    {
        OwnerId = ownerId;
        SideIndex = sideIndex;
        SubIndex = subIndex;
        Start = start;
        End = end;
    }

    /// <summary>The source element of the edge.</summary>
    public long OwnerId { get; }

    /// <summary>The edge index inside the source polygon.</summary>
    public int SideIndex { get; }

    /// <summary>The sub-edge index after the arrangement split.</summary>
    public int SubIndex { get; }

    /// <summary>Start point, feet.</summary>
    public PlanPoint Start { get; set; }

    /// <summary>End point, feet.</summary>
    public PlanPoint End { get; set; }

    /// <summary>True when stitching reversed the side relative to its source direction.</summary>
    public bool Reversed { get; set; }

    /// <summary>The side length, feet.</summary>
    public double Length => Start.DistanceTo(End);
}
