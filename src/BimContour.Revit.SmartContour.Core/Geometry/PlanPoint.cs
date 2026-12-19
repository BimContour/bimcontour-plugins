using System;

namespace BimContour.Revit.SmartContour.Core.Geometry;

/// <summary>
///     A point of the building plan in feet. The Z coordinate is deliberately absent: every algorithm
///     in this assembly works on the plan projection.
/// </summary>
public readonly struct PlanPoint : IEquatable<PlanPoint>
{
    /// <summary>Creates a plan point.</summary>
    public PlanPoint(double x, double y)
    {
        X = x;
        Y = y;
    }

    /// <summary>The X coordinate, feet.</summary>
    public double X { get; }

    /// <summary>The Y coordinate, feet.</summary>
    public double Y { get; }

    /// <summary>Euclidean distance to <paramref name="other" />, feet.</summary>
    public double DistanceTo(PlanPoint other)
    {
        var deltaX = other.X - X;
        var deltaY = other.Y - Y;
        return Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
    }

    /// <summary>True when the point lies within <paramref name="tolerance" /> feet of <paramref name="other" />.</summary>
    public bool IsCloseTo(PlanPoint other, double tolerance) => DistanceTo(other) <= tolerance;

    /// <summary>Adds a vector.</summary>
    public static PlanPoint operator +(PlanPoint point, PlanPoint vector) => new(point.X + vector.X, point.Y + vector.Y);

    /// <summary>Subtracts a point, producing a vector.</summary>
    public static PlanPoint operator -(PlanPoint point, PlanPoint other) => new(point.X - other.X, point.Y - other.Y);

    /// <summary>Scales a vector.</summary>
    public static PlanPoint operator *(PlanPoint point, double factor) => new(point.X * factor, point.Y * factor);

    /// <inheritdoc />
    public bool Equals(PlanPoint other) => X.Equals(other.X) && Y.Equals(other.Y);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is PlanPoint other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            return (X.GetHashCode() * 397) ^ Y.GetHashCode();
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"({X:0.###}; {Y:0.###})";
}
