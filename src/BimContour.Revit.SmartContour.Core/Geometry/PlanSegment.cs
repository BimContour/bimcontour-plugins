using System;

namespace BimContour.Revit.SmartContour.Core.Geometry;

/// <summary>
///     A directed plan segment in feet: the start and end points with the usual projection and
///     distance helpers. Used by the dimension chain planner and the Revit reference collector.
/// </summary>
public readonly struct PlanSegment
{
    /// <summary>Creates a segment.</summary>
    public PlanSegment(PlanPoint start, PlanPoint end)
    {
        Start = start;
        End = end;
    }

    /// <summary>Start point, feet.</summary>
    public PlanPoint Start { get; }

    /// <summary>End point, feet.</summary>
    public PlanPoint End { get; }

    /// <summary>The segment length, feet.</summary>
    public double Length => Start.DistanceTo(End);

    /// <summary>The direction vector from start to end.</summary>
    public PlanPoint Direction => End - Start;

    /// <summary>The parameter of the point projection on the infinite segment line.</summary>
    public double ProjectionParameter(PlanPoint point)
    {
        var direction = Direction;
        var lengthSquared = direction.X * direction.X + direction.Y * direction.Y;
        if (lengthSquared <= 1e-24) return 0.0;

        return ((point.X - Start.X) * direction.X + (point.Y - Start.Y) * direction.Y) / lengthSquared;
    }

    /// <summary>The point at the parameter t along the segment.</summary>
    public PlanPoint PointAt(double t) => new(Start.X + (End.X - Start.X) * t, Start.Y + (End.Y - Start.Y) * t);

    /// <summary>True when one of the segment ends lies within the tolerance of the point.</summary>
    public bool IsNearEndpoint(PlanPoint point, double tolerance) =>
        Start.IsCloseTo(point, tolerance) || End.IsCloseTo(point, tolerance);

    /// <summary>The distance from the point to the segment, feet.</summary>
    public double DistanceTo(PlanPoint point)
    {
        var t = Math.Max(0.0, Math.Min(1.0, ProjectionParameter(point)));
        return point.DistanceTo(PointAt(t));
    }
}
