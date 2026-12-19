using System;

namespace BimContour.Revit.WallByFace.Core.Geometry;

/// <summary>
///     A directed plan curve in feet: the base of the wall contour segments. The direction gives the
///     contour traversal order, so the positive offset side is the left one.
/// </summary>
public abstract class PlanCurve
{
    /// <summary>The curve kind.</summary>
    public abstract PlanCurveKind Kind { get; }

    /// <summary>The start point, feet.</summary>
    public abstract PlanPoint Start { get; }

    /// <summary>The end point, feet.</summary>
    public abstract PlanPoint End { get; }

    /// <summary>The curve length, feet.</summary>
    public abstract double Length { get; }

    /// <summary>The point at the parameter <paramref name="t" />; 0 is the start, 1 is the end.</summary>
    public abstract PlanPoint PointAt(double t);

    /// <summary>The unit direction of the curve at the parameter <paramref name="t" />.</summary>
    public abstract PlanPoint TangentAt(double t);

    /// <summary>The same curve traversed in the opposite direction.</summary>
    public abstract PlanCurve Reversed();

    /// <summary>
    ///     The curve shifted to the left by <paramref name="signedDistance" /> feet: a positive
    ///     distance moves the curve to the left of its direction, a negative one to the right.
    /// </summary>
    /// <exception cref="ArgumentException">The offset degenerates the curve: an arc loses its radius.</exception>
    public abstract PlanCurve Offset(double signedDistance);

    /// <summary>
    ///     True when the end tangent of this curve and the start tangent of <paramref name="next" />
    ///     point in the same direction, i.e. the joint is G1 smooth. The tolerance is the sine of the
    ///     maximum angle between the unit tangents.
    /// </summary>
    public abstract bool IsTangentTo(PlanCurve next, double tolerance);

    /// <summary>True when the two unit tangents at the joint are aligned within the tolerance.</summary>
    protected static bool AreTangentsAligned(PlanPoint first, PlanPoint second, double tolerance) =>
        first.Dot(second) > 0.0 && Math.Abs(first.Cross(second)) <= tolerance;
}
