using System;

namespace BimContour.Revit.DuplicateFinder.Core.Geometry;

/// <summary>
///     An axis-aligned box in Revit internal units. The duplicate detector compares the boxes of
///     elements: the centre offset and the per-axis size difference are exactly the «geometry with
///     tolerance» the user sets in millimetres.
/// </summary>
public readonly struct Bounds3
{
    private const double Tolerance = 1e-9;

    /// <summary>
    ///     The empty box: unions with it return the other box unchanged. Built through the private
    ///     constructor so the infinities are not normalized into a real box.
    /// </summary>
    public static Bounds3 Empty { get; } =
        new(Point3.All(double.PositiveInfinity), Point3.All(double.NegativeInfinity), normalize: false);

    /// <summary>Initializes the box from its opposite corners; the corners may come in any order.</summary>
    public Bounds3(Point3 first, Point3 second)
        : this(first, second, normalize: true)
    {
    }

    private Bounds3(Point3 first, Point3 second, bool normalize)
    {
        if (normalize)
        {
            Min = new Point3(
                Math.Min(first.X, second.X),
                Math.Min(first.Y, second.Y),
                Math.Min(first.Z, second.Z));
            Max = new Point3(
                Math.Max(first.X, second.X),
                Math.Max(first.Y, second.Y),
                Math.Max(first.Z, second.Z));
        }
        else
        {
            Min = first;
            Max = second;
        }
    }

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

    /// <summary>The box volume; both a flat and an empty box have no volume.</summary>
    public double Volume
    {
        get
        {
            if (IsEmpty) return 0;

            var size = Size;
            return size.X <= 0 || size.Y <= 0 || size.Z <= 0 ? 0 : size.X * size.Y * size.Z;
        }
    }

    /// <summary>Grows the box by the given offset on every axis.</summary>
    public Bounds3 Padded(double padding)
    {
        if (IsEmpty) return this;

        var offset = Math.Max(0, padding);
        return new Bounds3(
            new Point3(Min.X - offset, Min.Y - offset, Min.Z - offset),
            new Point3(Max.X + offset, Max.Y + offset, Max.Z + offset));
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

    /// <summary>The volume shared by the two boxes; zero when they do not intersect.</summary>
    public double OverlapVolume(Bounds3 other)
    {
        if (IsEmpty || other.IsEmpty) return 0;

        var overlapX = Math.Min(Max.X, other.Max.X) - Math.Max(Min.X, other.Min.X);
        if (overlapX <= 0) return 0;

        var overlapY = Math.Min(Max.Y, other.Max.Y) - Math.Max(Min.Y, other.Min.Y);
        if (overlapY <= 0) return 0;

        var overlapZ = Math.Min(Max.Z, other.Max.Z) - Math.Max(Min.Z, other.Min.Z);
        if (overlapZ <= 0) return 0;

        return overlapX * overlapY * overlapZ;
    }

    /// <inheritdoc />
    public override string ToString() => IsEmpty ? "empty" : $"{Min} – {Max}";
}
