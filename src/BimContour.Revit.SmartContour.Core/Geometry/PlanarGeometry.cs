using System;
using System.Collections.Generic;

namespace BimContour.Revit.SmartContour.Core.Geometry;

/// <summary>
///     Planar geometry primitives over <see cref="PlanPoint" />: segment intersections for the edge
///     arrangement, projection, interpolation, splitting, polygon area and point-in-polygon. No Revit
///     types are involved, so every primitive is unit tested directly.
/// </summary>
public static class PlanarGeometry
{
    /// <summary>
    ///     Computes the intersection of two segments with the given tolerance. A proper or endpoint
    ///     intersection returns the parameters on both segments; a collinear overlap returns the
    ///     overlap interval on both. A shared vertex or a point touch returns
    ///     <see cref="SegmentIntersectionKind.None" />: the vertices already coincide within the
    ///     stitching tolerance.
    /// </summary>
    public static SegmentIntersection ComputeIntersection(
        PlanPoint a1,
        PlanPoint a2,
        PlanPoint b1,
        PlanPoint b2,
        double tolerance)
    {
        var deltaAx = a2.X - a1.X;
        var deltaAy = a2.Y - a1.Y;
        var deltaBx = b2.X - b1.X;
        var deltaBy = b2.Y - b1.Y;
        var lengthA = Math.Sqrt(deltaAx * deltaAx + deltaAy * deltaAy);
        var lengthB = Math.Sqrt(deltaBx * deltaBx + deltaBy * deltaBy);
        if (lengthA <= 1e-12 || lengthB <= 1e-12) return SegmentIntersection.None;

        var cross = deltaAx * deltaBy - deltaAy * deltaBx;
        if (Math.Abs(cross) > tolerance * Math.Max(lengthA, lengthB))
        {
            var relativeX = b1.X - a1.X;
            var relativeY = b1.Y - a1.Y;
            var ta = (relativeX * deltaBy - relativeY * deltaBx) / cross;
            var tb = (relativeX * deltaAy - relativeY * deltaAx) / cross;
            var toleranceA = tolerance / lengthA;
            var toleranceB = tolerance / lengthB;
            var aInterior = ta > toleranceA && ta < 1.0 - toleranceA;
            var bInterior = tb > toleranceB && tb < 1.0 - toleranceB;

            if (aInterior && bInterior)
                return SegmentIntersection.At(SegmentIntersectionKind.Proper, ta, tb);

            if (aInterior && tb >= -toleranceB && tb <= 1.0 + toleranceB)
                return SegmentIntersection.At(SegmentIntersectionKind.EndpointTouch, ta, Clamp01(tb));

            if (bInterior && ta >= -toleranceA && ta <= 1.0 + toleranceA)
                return SegmentIntersection.At(SegmentIntersectionKind.EndpointTouch, Clamp01(ta), tb);

            return SegmentIntersection.None;
        }

        var distance = Math.Abs((b1.X - a1.X) * deltaAy - (b1.Y - a1.Y) * deltaAx) / lengthA;
        if (distance > tolerance) return SegmentIntersection.None;

        var lengthASquared = deltaAx * deltaAx + deltaAy * deltaAy;
        var tb1 = ((b1.X - a1.X) * deltaAx + (b1.Y - a1.Y) * deltaAy) / lengthASquared;
        var tb2 = ((b2.X - a1.X) * deltaAx + (b2.Y - a1.Y) * deltaAy) / lengthASquared;
        var overlapStart = Math.Max(0.0, Math.Min(tb1, tb2));
        var overlapEnd = Math.Min(1.0, Math.Max(tb1, tb2));
        if ((overlapEnd - overlapStart) * lengthA <= tolerance) return SegmentIntersection.None;

        var overlapTb0 = ProjectT(Lerp(a1, a2, overlapStart), b1, b2);
        var overlapTb1 = ProjectT(Lerp(a1, a2, overlapEnd), b1, b2);
        return SegmentIntersection.Overlap(
            overlapStart,
            overlapEnd,
            Math.Min(overlapTb0, overlapTb1),
            Math.Max(overlapTb0, overlapTb1));
    }

    /// <summary>True when the point lies within <paramref name="tolerance" /> of the segment.</summary>
    public static bool IsPointOnSegment(PlanPoint point, PlanPoint a, PlanPoint b, double tolerance) =>
        DistanceToSegment(point, a, b) <= tolerance;

    /// <summary>The parameter of the point projection on the segment (a, b); outside [0, 1] past an end.</summary>
    public static double ProjectT(PlanPoint point, PlanPoint a, PlanPoint b)
    {
        var deltaX = b.X - a.X;
        var deltaY = b.Y - a.Y;
        var lengthSquared = deltaX * deltaX + deltaY * deltaY;
        if (lengthSquared <= 1e-24) return 0.0;

        return ((point.X - a.X) * deltaX + (point.Y - a.Y) * deltaY) / lengthSquared;
    }

    /// <summary>Interpolates between the points by <paramref name="t" />.</summary>
    public static PlanPoint Lerp(PlanPoint a, PlanPoint b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    /// <summary>
    ///     Splits the segment (a, b) at the parameters in (0, 1). Parameters outside the interval are
    ///     ignored; an empty list returns the whole segment.
    /// </summary>
    public static List<(PlanPoint Start, PlanPoint End, double T0, double T1)> SplitByParams(
        PlanPoint a,
        PlanPoint b,
        IReadOnlyList<double> parameters)
    {
        var parts = new List<(PlanPoint Start, PlanPoint End, double T0, double T1)>();
        if (parameters is null || parameters.Count == 0)
        {
            parts.Add((a, b, 0.0, 1.0));
            return parts;
        }

        var sorted = new List<double>(parameters);
        sorted.Sort();

        var previous = 0.0;
        var previousPoint = a;
        foreach (var parameter in sorted)
        {
            if (parameter <= 0.0 || parameter >= 1.0) continue;

            var point = Lerp(a, b, parameter);
            parts.Add((previousPoint, point, previous, parameter));
            previousPoint = point;
            previous = parameter;
        }

        parts.Add((previousPoint, b, previous, 1.0));
        return parts;
    }

    /// <summary>The signed plan area of a closed loop; positive is counter-clockwise.</summary>
    public static double SignedArea(IReadOnlyList<PlanPoint> loop)
    {
        if (loop is null) throw new ArgumentNullException(nameof(loop));

        var sum = 0.0;
        for (var index = 0; index < loop.Count; index++)
        {
            var current = loop[index];
            var next = loop[(index + 1) % loop.Count];
            sum += current.X * next.Y - next.X * current.Y;
        }

        return sum / 2.0;
    }

    /// <summary>True when the point lies inside the loop by the even-odd rule; the boundary is not tested.</summary>
    public static bool IsPointInPolygon(PlanPoint point, IReadOnlyList<PlanPoint> loop)
    {
        if (loop is null) throw new ArgumentNullException(nameof(loop));

        var inside = false;
        for (int index = 0, previous = loop.Count - 1; index < loop.Count; previous = index++)
        {
            var currentPoint = loop[index];
            var previousPoint = loop[previous];
            if ((currentPoint.Y > point.Y) == (previousPoint.Y > point.Y)) continue;

            var intersectionX = (previousPoint.X - currentPoint.X) *
                (point.Y - currentPoint.Y) / (previousPoint.Y - currentPoint.Y) + currentPoint.X;
            if (point.X < intersectionX) inside = !inside;
        }

        return inside;
    }

    /// <summary>The distance from the point to the segment (a, b), feet.</summary>
    public static double DistanceToSegment(PlanPoint point, PlanPoint a, PlanPoint b)
    {
        var t = Clamp01(ProjectT(point, a, b));
        var projected = Lerp(a, b, t);
        return point.DistanceTo(projected);
    }

    /// <summary>The angle between two directions in degrees, 0 to 180.</summary>
    public static double AngleDegrees(PlanPoint first, PlanPoint second)
    {
        var cross = first.X * second.Y - first.Y * second.X;
        var dot = first.X * second.X + first.Y * second.Y;
        return Math.Atan2(Math.Abs(cross), dot) * 180.0 / Math.PI;
    }

    /// <summary>The perpendicular distance from the point to the infinite line through the direction.</summary>
    public static double PerpendicularDistance(PlanPoint lineStart, PlanPoint direction, PlanPoint point)
    {
        var deltaX = point.X - lineStart.X;
        var deltaY = point.Y - lineStart.Y;
        var length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
        if (length <= 1e-12) return point.DistanceTo(lineStart);

        return Math.Abs(direction.X * deltaY - direction.Y * deltaX) / length;
    }

    private static double Clamp01(double value) => value < 0.0 ? 0.0 : value > 1.0 ? 1.0 : value;
}
