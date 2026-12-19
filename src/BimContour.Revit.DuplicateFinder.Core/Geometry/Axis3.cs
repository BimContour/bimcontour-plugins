using System;

namespace BimContour.Revit.DuplicateFinder.Core.Geometry;

/// <summary>
///     A straight segment in Revit's internal units — the location axis of a linear element (a beam, a
///     column, a pipe). The duplicate detector matches such elements by their axes: a copy drawn on the
///     same axis with another slope is the same physical element, even when the boxes no longer coincide.
/// </summary>
public readonly struct Axis3 : IEquatable<Axis3>
{
    private const double Tolerance = 1e-9;

    /// <summary>Initializes an axis from its two ends.</summary>
    public Axis3(Point3 start, Point3 end)
    {
        Start = start;
        End = end;
    }

    /// <summary>The first end of the axis.</summary>
    public Point3 Start { get; }

    /// <summary>The second end of the axis.</summary>
    public Point3 End { get; }

    /// <summary>The length of the axis.</summary>
    public double Length => Start.DistanceTo(End);

    /// <summary>Whether the axis is missing or has no length.</summary>
    public bool IsEmpty => Length <= Tolerance;

    /// <summary>The unit direction from <see cref="Start" /> to <see cref="End" />; zero when the axis is empty.</summary>
    public Point3 Direction => IsEmpty ? Point3.All(0) : (End - Start) / Length;

    /// <inheritdoc />
    public bool Equals(Axis3 other) => Start.Equals(other.Start) && End.Equals(other.End);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Axis3 other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            return (Start.GetHashCode() * 397) ^ End.GetHashCode();
        }
    }

    /// <inheritdoc />
    public override string ToString() => IsEmpty ? "empty" : $"{Start} – {End}";
}
