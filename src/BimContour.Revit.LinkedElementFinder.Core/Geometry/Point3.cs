using System;

namespace BimContour.Revit.LinkedElementFinder.Core.Geometry;

/// <summary>
///     A point or vector in Revit's internal units (feet). Kept in the domain layer so the box math
///     (fitting a section box, transforming a linked element's box into the host model) is covered by
///     unit tests without a Revit process.
/// </summary>
public readonly struct Point3 : IEquatable<Point3>
{
    /// <summary>Initializes a point from its coordinates.</summary>
    public Point3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    /// <summary>Creates a point with all coordinates set to <paramref name="value" />.</summary>
    public static Point3 All(double value) => new(value, value, value);

    public double X { get; }

    public double Y { get; }

    public double Z { get; }

    public static Point3 operator +(Point3 left, Point3 right) => new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

    public static Point3 operator -(Point3 left, Point3 right) => new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

    public static Point3 operator *(Point3 point, double factor) => new(point.X * factor, point.Y * factor, point.Z * factor);

    public static Point3 operator /(Point3 point, double divisor) => new(point.X / divisor, point.Y / divisor, point.Z / divisor);

    /// <summary>The Euclidean length.</summary>
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    /// <summary>The same direction with unit length; a zero vector stays zero.</summary>
    public Point3 Normalized()
    {
        var length = Length;
        return length <= 1e-12 ? this : this / length;
    }

    public double DistanceTo(Point3 other) => (this - other).Length;

    /// <inheritdoc />
    public bool Equals(Point3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Point3 other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = X.GetHashCode();
            hash = (hash * 397) ^ Y.GetHashCode();
            hash = (hash * 397) ^ Z.GetHashCode();
            return hash;
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"({X:0.###}, {Y:0.###}, {Z:0.###})";
}
