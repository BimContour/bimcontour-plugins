namespace BimContour.Revit.SmartContour.Core.Geometry;

/// <summary>The kind of intersection of two plan segments.</summary>
public enum SegmentIntersectionKind
{
    /// <summary>No split is needed: the segments are disjoint, parallel apart, or touch at a shared vertex.</summary>
    None,

    /// <summary>Both intersection parameters lie strictly inside their segments.</summary>
    Proper,

    /// <summary>An endpoint of one segment lies on the interior of the other.</summary>
    EndpointTouch,

    /// <summary>The collinear segments overlap over a span longer than the tolerance.</summary>
    CollinearOverlap
}

/// <summary>
///     The result of a segment intersection: the kind and the split parameters. The parameters of a
///     proper or endpoint-touch intersection are stored in <see cref="Ta" /> and <see cref="Tb" />;
///     a collinear overlap stores the overlap interval on both segments.
/// </summary>
public readonly struct SegmentIntersection
{
    private SegmentIntersection(
        SegmentIntersectionKind kind,
        double ta,
        double tb,
        double overlapTa0,
        double overlapTa1,
        double overlapTb0,
        double overlapTb1)
    {
        Kind = kind;
        Ta = ta;
        Tb = tb;
        OverlapTa0 = overlapTa0;
        OverlapTa1 = overlapTa1;
        OverlapTb0 = overlapTb0;
        OverlapTb1 = overlapTb1;
    }

    /// <summary>The intersection kind.</summary>
    public SegmentIntersectionKind Kind { get; }

    /// <summary>The parameter on the first segment.</summary>
    public double Ta { get; }

    /// <summary>The parameter on the second segment.</summary>
    public double Tb { get; }

    /// <summary>Start of the overlap on the first segment.</summary>
    public double OverlapTa0 { get; }

    /// <summary>End of the overlap on the first segment.</summary>
    public double OverlapTa1 { get; }

    /// <summary>Start of the overlap on the second segment.</summary>
    public double OverlapTb0 { get; }

    /// <summary>End of the overlap on the second segment.</summary>
    public double OverlapTb1 { get; }

    /// <summary>True when the intersection requires splitting at least one segment.</summary>
    public bool RequiresSplit => Kind is SegmentIntersectionKind.Proper
        or SegmentIntersectionKind.EndpointTouch
        or SegmentIntersectionKind.CollinearOverlap;

    /// <summary>No split is needed.</summary>
    public static SegmentIntersection None => default;

    /// <summary>A proper or endpoint-touch intersection.</summary>
    public static SegmentIntersection At(SegmentIntersectionKind kind, double ta, double tb) =>
        new(kind, ta, tb, 0.0, 0.0, 0.0, 0.0);

    /// <summary>A collinear overlap with its interval on both segments.</summary>
    public static SegmentIntersection Overlap(
        double overlapTa0,
        double overlapTa1,
        double overlapTb0,
        double overlapTb1) =>
        new(SegmentIntersectionKind.CollinearOverlap, 0.0, 0.0, overlapTa0, overlapTa1, overlapTb0, overlapTb1);
}
