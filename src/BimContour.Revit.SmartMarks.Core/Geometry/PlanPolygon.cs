using System;
using System.Collections.Generic;

namespace BimContour.Revit.SmartMarks.Core.Geometry;

/// <summary>
///     A simple closed polygon (no self-intersections) in the model plane, in millimetres. The first
///     point is not repeated at the end. It carries the geometric predicates the planner needs: point
///     and rectangle containment, rectangle intersection, distance to the boundary and a ray hit used to
///     put a leader end near a wall.
/// </summary>
public sealed class PlanPolygon
{
    private const double Epsilon = 1e-9;

    private readonly PlanPoint[] _points;

    /// <summary>Creates a polygon from at least three points; the closing point is added implicitly.</summary>
    public PlanPolygon(IReadOnlyList<PlanPoint> points)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));
        if (points.Count < 3)
            throw new ArgumentException("A polygon needs at least three points.", nameof(points));

        _points = new PlanPoint[points.Count];
        for (var index = 0; index < points.Count; index++) _points[index] = points[index];

        Bounds = ComputeBounds(_points);
        SignedArea = ComputeSignedArea(_points);
    }

    /// <summary>The polygon vertices in order; the first point is not repeated.</summary>
    public IReadOnlyList<PlanPoint> Points => _points;

    /// <summary>The axis-aligned bounds of the vertices.</summary>
    public PlanRect Bounds { get; }

    /// <summary>The signed area: positive for counter-clockwise, negative for clockwise.</summary>
    public double SignedArea { get; }

    /// <summary>The absolute area, mm².</summary>
    public double Area => Math.Abs(SignedArea);

    /// <summary>The area centroid; falls back to the average vertex for degenerate polygons.</summary>
    public PlanPoint Centroid
    {
        get
        {
            if (Math.Abs(SignedArea) < Epsilon) return AveragePoint(_points);

            var cx = 0.0;
            var cy = 0.0;
            for (var index = 0; index < _points.Length; index++)
            {
                var current = _points[index];
                var next = _points[(index + 1) % _points.Length];
                var cross = current.X * next.Y - next.X * current.Y;
                cx += (current.X + next.X) * cross;
                cy += (current.Y + next.Y) * cross;
            }

            var factor = 1.0 / (6.0 * SignedArea);
            return new PlanPoint(cx * factor, cy * factor);
        }
    }

    /// <summary>
    ///     True when the point is inside the polygon or on its boundary. Boundary points count as
    ///     inside: a tag placed exactly against a wall is still geometrically in the room, and the
    ///     clearance score is what pushes it away from the wall.
    /// </summary>
    public bool Contains(PlanPoint point)
    {
        if (IsPointOnBoundary(point)) return true;

        var inside = false;
        for (int current = 0, previous = _points.Length - 1; current < _points.Length; previous = current++)
        {
            var a = _points[current];
            var b = _points[previous];
            var crossesY = (a.Y > point.Y) != (b.Y > point.Y);
            if (!crossesY) continue;

            var intersectX = (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X;
            if (point.X < intersectX) inside = !inside;
        }

        return inside;
    }

    /// <summary>
    ///     True when the rectangle lies completely inside the polygon. Four corners inside are not
    ///     enough for concave rooms: a concave notch or a boundary segment can cut through the rectangle
    ///     while all its corners stay inside.
    /// </summary>
    public bool Contains(PlanRect rect)
    {
        if (!Contains(new PlanPoint(rect.MinX, rect.MinY)) ||
            !Contains(new PlanPoint(rect.MaxX, rect.MinY)) ||
            !Contains(new PlanPoint(rect.MaxX, rect.MaxY)) ||
            !Contains(new PlanPoint(rect.MinX, rect.MaxY)))
            return false;

        // A polygon vertex strictly inside the tag rectangle means the rectangle covers a corner of the
        // room outline; even when all four rectangle corners are inside, the tag would sit on the wall.
        foreach (var point in _points)
            if (IsStrictlyInsideRect(point, rect))
                return false;

        // A boundary segment crossing an edge of the rectangle cuts the rectangle; reject it.
        for (var index = 0; index < _points.Length; index++)
        {
            var a = _points[index];
            var b = _points[(index + 1) % _points.Length];
            if (CrossesRectProperly(a, b, rect)) return false;
        }

        return true;
    }

    /// <summary>True when the rectangle overlaps the polygon (area or boundary contact).</summary>
    public bool Intersects(PlanRect rect)
    {
        if (Contains(rect.Center)) return true;

        foreach (var point in _points)
            if (rect.Contains(point))
                return true;

        for (var index = 0; index < _points.Length; index++)
        {
            var a = _points[index];
            var b = _points[(index + 1) % _points.Length];
            if (CrossesRect(a, b, rect)) return true;
        }

        return false;
    }

    /// <summary>
    ///     The shortest distance between the rectangle and the polygon boundary; zero when the
    ///     rectangle touches or crosses the boundary. A rectangle wholly inside the polygon has a
    ///     positive distance, which is exactly the clearance the planner scores.
    /// </summary>
    public double DistanceTo(PlanRect rect)
    {
        foreach (var point in _points)
            if (IsStrictlyInsideRect(point, rect))
                return 0.0;

        var minimum = double.MaxValue;
        for (var index = 0; index < _points.Length; index++)
        {
            var a = _points[index];
            var b = _points[(index + 1) % _points.Length];
            var distance = SegmentToRectDistance(a, b, rect);
            if (distance < minimum) minimum = distance;
        }

        return minimum;
    }

    /// <summary>
    ///     The nearest intersection of a ray with the polygon boundary. The direction must be a unit
    ///     vector; the returned distance is in millimetres. A ray starting on the boundary needs a
    ///     positive distance, so the first forward edge is found.
    /// </summary>
    public bool TryRayHit(PlanPoint origin, PlanPoint direction, out PlanPoint hit, out double distance)
    {
        hit = default;
        distance = double.MaxValue;

        for (var index = 0; index < _points.Length; index++)
        {
            var a = _points[index];
            var b = _points[(index + 1) % _points.Length];
            if (!TryRaySegmentHit(origin, direction, a, b, out var t, out var u)) continue;
            if (t <= Epsilon || u < -Epsilon || u > 1.0 + Epsilon) continue;

            if (t >= distance) continue;
            distance = t;
            hit = origin.Offset(direction.X * t, direction.Y * t);
        }

        return distance < double.MaxValue;
    }

    /// <summary>True when the point lies on a polygon edge.</summary>
    public bool IsPointOnBoundary(PlanPoint point)
    {
        for (var index = 0; index < _points.Length; index++)
        {
            var a = _points[index];
            var b = _points[(index + 1) % _points.Length];
            if (DistancePointToSegment(point, a, b) <= 1e-6) return true;
        }

        return false;
    }

    /// <summary>The bounds of a point list.</summary>
    public static PlanRect ComputeBounds(IReadOnlyList<PlanPoint> points)
    {
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        foreach (var point in points)
        {
            if (point.X < minX) minX = point.X;
            if (point.Y < minY) minY = point.Y;
            if (point.X > maxX) maxX = point.X;
            if (point.Y > maxY) maxY = point.Y;
        }

        return new PlanRect(minX, minY, maxX, maxY);
    }

    private static double ComputeSignedArea(IReadOnlyList<PlanPoint> points)
    {
        var sum = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            var a = points[index];
            var b = points[(index + 1) % points.Count];
            sum += a.X * b.Y - b.X * a.Y;
        }

        return sum / 2.0;
    }

    private static PlanPoint AveragePoint(IReadOnlyList<PlanPoint> points)
    {
        var x = 0.0;
        var y = 0.0;
        foreach (var point in points)
        {
            x += point.X;
            y += point.Y;
        }

        return new PlanPoint(x / points.Count, y / points.Count);
    }

    private static bool IsStrictlyInsideRect(PlanPoint point, PlanRect rect) =>
        point.X > rect.MinX + Epsilon && point.X < rect.MaxX - Epsilon &&
        point.Y > rect.MinY + Epsilon && point.Y < rect.MaxY - Epsilon;

    private static bool CrossesRect(PlanPoint a, PlanPoint b, PlanRect rect)
    {
        var corners = new[]
        {
            new PlanPoint(rect.MinX, rect.MinY),
            new PlanPoint(rect.MaxX, rect.MinY),
            new PlanPoint(rect.MaxX, rect.MaxY),
            new PlanPoint(rect.MinX, rect.MaxY)
        };

        for (var index = 0; index < corners.Length; index++)
        {
            var c = corners[index];
            var d = corners[(index + 1) % corners.Length];
            if (SegmentsIntersectInclusive(a, b, c, d)) return true;
        }

        return false;
    }

    /// <summary>
    ///     True when the segment crosses the interior of the rectangle. Touching an edge is not a
    ///     crossing: a tag may sit exactly against a wall (the clearance score then pushes it away).
    /// </summary>
    private static bool CrossesRectProperly(PlanPoint a, PlanPoint b, PlanRect rect)
    {
        var corners = new[]
        {
            new PlanPoint(rect.MinX, rect.MinY),
            new PlanPoint(rect.MaxX, rect.MinY),
            new PlanPoint(rect.MaxX, rect.MaxY),
            new PlanPoint(rect.MinX, rect.MaxY)
        };

        for (var index = 0; index < corners.Length; index++)
        {
            var c = corners[index];
            var d = corners[(index + 1) % corners.Length];
            if (SegmentsProperlyIntersect(a, b, c, d)) return true;
        }

        return false;
    }

    private static double SegmentToRectDistance(PlanPoint a, PlanPoint b, PlanRect rect)
    {
        var corners = new[]
        {
            new PlanPoint(rect.MinX, rect.MinY),
            new PlanPoint(rect.MaxX, rect.MinY),
            new PlanPoint(rect.MaxX, rect.MaxY),
            new PlanPoint(rect.MinX, rect.MaxY)
        };

        var minimum = double.MaxValue;
        for (var index = 0; index < corners.Length; index++)
        {
            var c = corners[index];
            var d = corners[(index + 1) % corners.Length];
            var distance = SegmentToSegmentDistance(a, b, c, d);
            if (distance < minimum) minimum = distance;
        }

        return minimum;
    }

    private static double SegmentToSegmentDistance(PlanPoint a, PlanPoint b, PlanPoint c, PlanPoint d)
    {
        if (SegmentsIntersectInclusive(a, b, c, d)) return 0.0;

        var minimum = DistancePointToSegment(a, c, d);
        minimum = Math.Min(minimum, DistancePointToSegment(b, c, d));
        minimum = Math.Min(minimum, DistancePointToSegment(c, a, b));
        minimum = Math.Min(minimum, DistancePointToSegment(d, a, b));
        return minimum;
    }

    private static double DistancePointToSegment(PlanPoint point, PlanPoint a, PlanPoint b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared < Epsilon)
        {
            var ex = point.X - a.X;
            var ey = point.Y - a.Y;
            return Math.Sqrt(ex * ex + ey * ey);
        }

        var t = ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lengthSquared;
        if (t < 0.0) t = 0.0;
        else if (t > 1.0) t = 1.0;

        var cx = a.X + t * dx;
        var cy = a.Y + t * dy;
        var px = point.X - cx;
        var py = point.Y - cy;
        return Math.Sqrt(px * px + py * py);
    }

    private static bool SegmentsProperlyIntersect(PlanPoint a, PlanPoint b, PlanPoint c, PlanPoint d)
    {
        var d1 = Cross(c, d, a);
        var d2 = Cross(c, d, b);
        var d3 = Cross(a, b, c);
        var d4 = Cross(a, b, d);

        return ((d1 > Epsilon && d2 < -Epsilon) || (d1 < -Epsilon && d2 > Epsilon)) &&
               ((d3 > Epsilon && d4 < -Epsilon) || (d3 < -Epsilon && d4 > Epsilon));
    }

    private static bool SegmentsIntersectInclusive(PlanPoint a, PlanPoint b, PlanPoint c, PlanPoint d)
    {
        var d1 = Cross(c, d, a);
        var d2 = Cross(c, d, b);
        var d3 = Cross(a, b, c);
        var d4 = Cross(a, b, d);

        var straddles = ((d1 > Epsilon && d2 < -Epsilon) || (d1 < -Epsilon && d2 > Epsilon)) &&
                        ((d3 > Epsilon && d4 < -Epsilon) || (d3 < -Epsilon && d4 > Epsilon));
        if (straddles) return true;

        if (Math.Abs(d1) <= Epsilon && OnSegment(c, d, a)) return true;
        if (Math.Abs(d2) <= Epsilon && OnSegment(c, d, b)) return true;
        if (Math.Abs(d3) <= Epsilon && OnSegment(a, b, c)) return true;
        if (Math.Abs(d4) <= Epsilon && OnSegment(a, b, d)) return true;
        return false;
    }

    private static bool TryRaySegmentHit(PlanPoint origin, PlanPoint direction, PlanPoint a, PlanPoint b,
        out double t, out double u)
    {
        t = 0.0;
        u = 0.0;

        var rx = direction.X;
        var ry = direction.Y;
        var sx = b.X - a.X;
        var sy = b.Y - a.Y;
        var denominator = rx * sy - ry * sx;
        if (Math.Abs(denominator) < Epsilon) return false;

        var qpx = a.X - origin.X;
        var qpy = a.Y - origin.Y;
        t = (qpx * sy - qpy * sx) / denominator;
        u = (qpx * ry - qpy * rx) / denominator;
        return true;
    }

    private static double Cross(PlanPoint origin, PlanPoint a, PlanPoint b) =>
        (a.X - origin.X) * (b.Y - origin.Y) - (a.Y - origin.Y) * (b.X - origin.X);

    private static bool OnSegment(PlanPoint a, PlanPoint b, PlanPoint point) =>
        point.X <= Math.Max(a.X, b.X) + Epsilon && point.X >= Math.Min(a.X, b.X) - Epsilon &&
        point.Y <= Math.Max(a.Y, b.Y) + Epsilon && point.Y >= Math.Min(a.Y, b.Y) - Epsilon;
}
