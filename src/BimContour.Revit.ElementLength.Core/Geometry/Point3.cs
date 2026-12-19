using System;

namespace BimContour.Revit.ElementLength.Core.Geometry;

/// <summary>
///     A point in millimeters: the plain value type the geometry pipeline works in, so the domain
///     logic never sees the Revit <c>XYZ</c> type.
/// </summary>
public readonly struct Point3 : IEquatable<Point3>
{
    public Point3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public double X { get; }

    public double Y { get; }

    public double Z { get; }

    public double Length => Math.Sqrt(Dot(this));

    public double Dot(Point3 other) => X * other.X + Y * other.Y + Z * other.Z;

    public Point3 Normalized() => this / Length;

    public static Point3 Cross(Point3 left, Point3 right)
    {
        return new Point3(
            left.Y * right.Z - left.Z * right.Y,
            left.Z * right.X - left.X * right.Z,
            left.X * right.Y - left.Y * right.X);
    }

    public static Point3 operator +(Point3 left, Point3 right) => new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

    public static Point3 operator -(Point3 left, Point3 right) => new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

    public static Point3 operator *(Point3 point, double scale) => new(point.X * scale, point.Y * scale, point.Z * scale);

    public static Point3 operator /(Point3 point, double divisor) => new(point.X / divisor, point.Y / divisor, point.Z / divisor);

    public bool Equals(Point3 other) => X.Equals(other.X) && Y.Equals(other.Y) && Z.Equals(other.Z);

    public override bool Equals(object? obj) => obj is Point3 other && Equals(other);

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
}
