using System;
using System.Collections.Generic;

namespace BimContour.Revit.SmartContour.Core.Geometry;

/// <summary>
///     An axis-aligned rectangle in the plan, feet. The constructor normalizes the corners, so
///     <see cref="MinX" /> is never greater than <see cref="MaxX" />.
/// </summary>
public readonly struct PlanBox
{
    /// <summary>Creates a box from two opposite corners.</summary>
    public PlanBox(double minX, double minY, double maxX, double maxY)
    {
        MinX = Math.Min(minX, maxX);
        MinY = Math.Min(minY, maxY);
        MaxX = Math.Max(minX, maxX);
        MaxY = Math.Max(minY, maxY);
    }

    /// <summary>Left edge, feet.</summary>
    public double MinX { get; }

    /// <summary>Bottom edge, feet.</summary>
    public double MinY { get; }

    /// <summary>Right edge, feet.</summary>
    public double MaxX { get; }

    /// <summary>Top edge, feet.</summary>
    public double MaxY { get; }

    /// <summary>Width, feet.</summary>
    public double Width => MaxX - MinX;

    /// <summary>Height, feet.</summary>
    public double Height => MaxY - MinY;

    /// <summary>Box centre.</summary>
    public PlanPoint Center => new((MinX + MaxX) / 2.0, (MinY + MaxY) / 2.0);

    /// <summary>True when the box has a positive area on both axes.</summary>
    public bool IsValid => Width > 0.0 && Height > 0.0;

    /// <summary>Creates the tight box around the points.</summary>
    public static PlanBox FromPoints(IEnumerable<PlanPoint> points)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));

        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        var any = false;
        foreach (var point in points)
        {
            any = true;
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
        }

        return any ? new PlanBox(minX, minY, maxX, maxY) : default;
    }

    /// <summary>Grows the box by <paramref name="padding" /> feet on every side.</summary>
    public PlanBox Expanded(double padding) => new(MinX - padding, MinY - padding, MaxX + padding, MaxY + padding);

    /// <summary>True when the boxes overlap or touch.</summary>
    public bool IntersectsWith(PlanBox other) =>
        MaxX >= other.MinX && other.MaxX >= MinX && MaxY >= other.MinY && other.MaxY >= MinY;

    /// <summary>True when the point lies inside the box or on its boundary.</summary>
    public bool Contains(PlanPoint point) =>
        point.X >= MinX && point.X <= MaxX && point.Y >= MinY && point.Y <= MaxY;

    /// <summary>The smallest box covering both boxes.</summary>
    public PlanBox Union(PlanBox other) => new(
        Math.Min(MinX, other.MinX),
        Math.Min(MinY, other.MinY),
        Math.Max(MaxX, other.MaxX),
        Math.Max(MaxY, other.MaxY));
}
