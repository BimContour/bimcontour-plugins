using System;

namespace BimContour.Revit.WallByFace.Core.Geometry;

/// <summary>
///     A point or a direction of the building plan in feet. The Z coordinate is deliberately absent:
///     the wall contour is a plan projection, so every length of this assembly is a plan length.
/// </summary>
public readonly struct PlanPoint : IEquatable<PlanPoint>
{
    private const double NormalizationEpsilon = 1e-12;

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

    /// <summary>The vector length, feet; zero for the origin.</summary>
    public double Length => Math.Sqrt(X * X + Y * Y);

    /// <summary>The unit vector of the same direction; the zero vector for a zero-length vector.</summary>
    public PlanPoint Normalized()
    {
        var length = Length;
        if (length <= NormalizationEpsilon) return default;

        return new PlanPoint(X / length, Y / length);
    }

    /// <summary>
    ///     The unit vector turned 90° to the left of this direction, i.e. the positive offset side of
    ///     a counter-clockwise contour.
    /// </summary>
    public PlanPoint LeftNormal()
    {
        var length = Length;
        if (length <= NormalizationEpsilon) return default;

        return new PlanPoint(-Y / length, X / length);
    }

    /// <summary>The distance to <paramref name="other" />, feet.</summary>
    public double DistanceTo(PlanPoint other)
    {
        var deltaX = other.X - X;
        var deltaY = other.Y - Y;
        return Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
    }

    /// <summary>True when the point lies within <paramref name="tolerance" /> feet of <paramref name="other" />.</summary>
    public bool IsAlmostEqual(PlanPoint other, double tolerance) => DistanceTo(other) <= tolerance;

    /// <summary>The dot product of this vector and <paramref name="other" />.</summary>
    public double Dot(PlanPoint other) => X * other.X + Y * other.Y;

    /// <summary>The cross product of this vector and <paramref name="other" /> (the Z component).</summary>
    public double Cross(PlanPoint other) => X * other.Y - Y * other.X;

    /// <summary>Adds two vectors.</summary>
    public static PlanPoint operator +(PlanPoint point, PlanPoint vector) =>
        new(point.X + vector.X, point.Y + vector.Y);

    /// <summary>Subtracts two vectors.</summary>
    public static PlanPoint operator -(PlanPoint point, PlanPoint other) =>
        new(point.X - other.X, point.Y - other.Y);

    /// <summary>Scales a vector.</summary>
    public static PlanPoint operator *(PlanPoint point, double factor) =>
        new(point.X * factor, point.Y * factor);

    /// <summary>The midpoint of the segment between the two points.</summary>
    public static PlanPoint Midpoint(PlanPoint first, PlanPoint second) =>
        new((first.X + second.X) / 2.0, (first.Y + second.Y) / 2.0);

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
}
