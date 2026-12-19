using System;

namespace BimContour.Revit.LinkedElementFinder.Core.Geometry;

/// <summary>
///     An axis-aligned box in Revit internal units. Used for the section box around the found
///     element and for the union of several elements' boxes, in host coordinates.
/// </summary>
public readonly struct Bounds3
{
    private const double Tolerance = 1e-9;

    /// <summary>Initializes the box from its opposite corners.</summary>
    public Bounds3(Point3 min, Point3 max)
    {
        Min = min;
        Max = max;
    }

    /// <summary>The empty box: unions with it return the other box unchanged.</summary>
    public static Bounds3 Empty => new(Point3.All(double.PositiveInfinity), Point3.All(double.NegativeInfinity));

    public Point3 Min { get; }

    public Point3 Max { get; }

    /// <summary>Whether nothing was added to the box yet.</summary>
    public bool IsEmpty => Max.X < Min.X || Max.Y < Min.Y || Max.Z < Min.Z;

    /// <summary>Whether the box has a positive extent on every axis (a point or a flat box is degenerate).</summary>
    public bool IsValid =>
        !IsEmpty
        && Max.X - Min.X > Tolerance
        && Max.Y - Min.Y > Tolerance
        && Max.Z - Min.Z > Tolerance;

    public Point3 Size => IsEmpty ? Point3.All(0) : new Point3(Max.X - Min.X, Max.Y - Min.Y, Max.Z - Min.Z);

    public Point3 Center => IsEmpty ? Point3.All(0) : (Min + Max) / 2.0;

    /// <summary>The length of the box diagonal; the camera distance is derived from it.</summary>
    public double Diagonal => IsEmpty ? 0 : (Max - Min).Length;

    /// <summary>Grows the box by the given offset on each axis.</summary>
    public Bounds3 Padded(double x, double y, double z)
    {
        if (IsEmpty) return this;

        var offsetX = Math.Max(0, x);
        var offsetY = Math.Max(0, y);
        var offsetZ = Math.Max(0, z);

        return new Bounds3(
            new Point3(Min.X - offsetX, Min.Y - offsetY, Min.Z - offsetZ),
            new Point3(Max.X + offsetX, Max.Y + offsetY, Max.Z + offsetZ));
    }

    /// <summary>
    ///     Grows every axis to at least <paramref name="minimumExtent" /> around the box centre. A point
    ///     or a flat box (a room without loadable geometry, a MEP point) would otherwise give a
    ///     zero-size section box, which Revit rejects or renders uselessly.
    /// </summary>
    public Bounds3 WithMinimumExtent(double minimumExtent)
    {
        if (IsEmpty || minimumExtent <= 0) return this;

        var size = Size;
        var center = Center;
        var half = new Point3(
            Math.Max(size.X, minimumExtent) / 2.0,
            Math.Max(size.Y, minimumExtent) / 2.0,
            Math.Max(size.Z, minimumExtent) / 2.0);

        return new Bounds3(center - half, center + half);
    }

    /// <summary>Returns the smallest box containing both inputs.</summary>
    public Bounds3 Union(Bounds3 other)
    {
        if (IsEmpty) return other;
        if (other.IsEmpty) return this;

        return new Bounds3(
            new Point3(Math.Min(Min.X, other.Min.X), Math.Min(Min.Y, other.Min.Y), Math.Min(Min.Z, other.Min.Z)),
            new Point3(Math.Max(Max.X, other.Max.X), Math.Max(Max.Y, other.Max.Y), Math.Max(Max.Z, other.Max.Z)));
    }

    /// <summary>
    ///     Maps the box through the transform: all eight corners are transformed and the result is the
    ///     axis-aligned box around them, so a rotated or mirrored link still gets a valid section box.
    /// </summary>
    public Bounds3 Transform(Affine3 transform)
    {
        if (IsEmpty) return this;

        var result = Empty;
        for (var index = 0; index < 8; index++)
        {
            var x = (index & 1) == 0 ? Min.X : Max.X;
            var y = (index & 2) == 0 ? Min.Y : Max.Y;
            var z = (index & 4) == 0 ? Min.Z : Max.Z;
            var corner = transform.TransformPoint(new Point3(x, y, z));
            result = result.Union(new Bounds3(corner, corner));
        }

        return result;
    }

    /// <inheritdoc />
    public override string ToString() => IsEmpty ? "empty" : $"{Min} – {Max}";
}
