using System;
using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Offsetting;

/// <summary>
///     One segment of the offset contour: the source contour segment, its offset curve and the signed
///     distance the curve was offset by.
/// </summary>
public sealed class OffsetSegment
{
    /// <summary>Creates the offset segment.</summary>
    /// <param name="source">The contour segment the curve is derived from.</param>
    /// <param name="curve">The offset curve, feet.</param>
    /// <param name="offsetDistance">The signed offset distance, feet; positive is the interior side.</param>
    public OffsetSegment(LoopSegment source, PlanCurve curve, double offsetDistance)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
        Curve = curve ?? throw new ArgumentNullException(nameof(curve));
        OffsetDistance = offsetDistance;
    }

    /// <summary>The contour segment the curve is derived from.</summary>
    public LoopSegment Source { get; }

    /// <summary>The offset curve, feet.</summary>
    public PlanCurve Curve { get; }

    /// <summary>The signed offset distance, feet; positive is the interior side.</summary>
    public double OffsetDistance { get; }
}
