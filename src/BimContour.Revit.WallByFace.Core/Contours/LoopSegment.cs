using System;
using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>
///     One wall of an assembled contour: the source wall plus the axis oriented along the contour
///     traversal.
/// </summary>
public sealed class LoopSegment
{
    /// <summary>Creates the contour segment.</summary>
    /// <param name="source">The source wall of the segment.</param>
    /// <param name="curve">The axis of the segment, oriented along the contour traversal, feet.</param>
    public LoopSegment(WallSegmentSource source, PlanCurve curve)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        Curve = curve ?? throw new ArgumentNullException(nameof(curve));
    }

    /// <summary>The source wall of the segment.</summary>
    public WallSegmentSource Source { get; }

    /// <summary>The axis of the segment, oriented along the contour traversal, feet.</summary>
    public PlanCurve Curve { get; }
}
