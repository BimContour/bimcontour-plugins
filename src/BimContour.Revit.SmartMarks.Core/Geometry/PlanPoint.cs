using System;

namespace BimContour.Revit.SmartMarks.Core.Geometry;

/// <summary>
///     A point in the model plane, in millimetres. The plug-in keeps every core algorithm in the same
///     unit as the user settings; the Revit layer converts to feet at the API boundary.
/// </summary>
public readonly struct PlanPoint : IEquatable<PlanPoint>
{
    /// <summary>Creates a point.</summary>
    public PlanPoint(double x, double y)
    {
        X = x;
        Y = y;
    }

    /// <summary>The X coordinate, mm.</summary>
    public double X { get; }

    /// <summary>The Y coordinate, mm.</summary>
    public double Y { get; }

    /// <summary>The distance to another point.</summary>
    public double DistanceTo(PlanPoint other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>True when the points are within <paramref name="tolerance" /> of each other.</summary>
    public bool IsCloseTo(PlanPoint other, double tolerance) => DistanceTo(other) <= tolerance;

    /// <summary>This point shifted by the given vector.</summary>
    public PlanPoint Offset(double dx, double dy) => new(X + dx, Y + dy);

    /// <inheritdoc />
    public bool Equals(PlanPoint other) => X.Equals(other.X) && Y.Equals(other.Y);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is PlanPoint other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => (X.GetHashCode() * 397) ^ Y.GetHashCode();

    /// <inheritdoc />
    public override string ToString() => FormattableString.Invariant($"({X:F1}; {Y:F1})");
}
