namespace BimContour.Revit.SmartContour.Core.Geometry;

/// <summary>
///     One plan edge of a source polygon: the owner element, the edge index inside that polygon and
///     the two plan points. <see cref="IsHole" /> marks an edge of an inner loop.
/// </summary>
public readonly struct PlanEdge
{
    /// <summary>Creates a plan edge.</summary>
    public PlanEdge(long ownerId, int sideIndex, PlanPoint start, PlanPoint end, bool isHole)
    {
        OwnerId = ownerId;
        SideIndex = sideIndex;
        Start = start;
        End = end;
        IsHole = isHole;
    }

    /// <summary>The document element this edge belongs to.</summary>
    public long OwnerId { get; }

    /// <summary>The edge index inside the owner polygon.</summary>
    public int SideIndex { get; }

    /// <summary>Start point, feet.</summary>
    public PlanPoint Start { get; }

    /// <summary>End point, feet.</summary>
    public PlanPoint End { get; }

    /// <summary>True when the edge belongs to an inner loop (an opening).</summary>
    public bool IsHole { get; }
}
