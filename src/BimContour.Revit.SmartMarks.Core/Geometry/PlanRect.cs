using System;

namespace BimContour.Revit.SmartMarks.Core.Geometry;

/// <summary>
///     An axis-aligned rectangle in the model plane, in millimetres. It is the only obstacle shape the
///     planner needs: an element's view bounding box is a conservative, cheap obstacle and a tag head is
///     a rectangle too.
/// </summary>
public readonly struct PlanRect
{
    /// <summary>Creates a rectangle. The corners may be given in any order.</summary>
    public PlanRect(double x1, double y1, double x2, double y2)
    {
        MinX = Math.Min(x1, x2);
        MinY = Math.Min(y1, y2);
        MaxX = Math.Max(x1, x2);
        MaxY = Math.Max(y1, y2);
    }

    /// <summary>The left edge, mm.</summary>
    public double MinX { get; }

    /// <summary>The bottom edge, mm.</summary>
    public double MinY { get; }

    /// <summary>The right edge, mm.</summary>
    public double MaxX { get; }

    /// <summary>The top edge, mm.</summary>
    public double MaxY { get; }

    /// <summary>The rectangle width, mm.</summary>
    public double Width => MaxX - MinX;

    /// <summary>The rectangle height, mm.</summary>
    public double Height => MaxY - MinY;

    /// <summary>The rectangle area, mm².</summary>
    public double Area => Math.Max(0.0, Width) * Math.Max(0.0, Height);

    /// <summary>The rectangle centre.</summary>
    public PlanPoint Center => new((MinX + MaxX) / 2.0, (MinY + MaxY) / 2.0);

    /// <summary>True when the rectangle has a positive area.</summary>
    public bool IsValid => Width > 0.0 && Height > 0.0;

    /// <summary>True when the point is inside the rectangle or on its edge.</summary>
    public bool Contains(PlanPoint point) =>
        point.X >= MinX && point.X <= MaxX && point.Y >= MinY && point.Y <= MaxY;

    /// <summary>True when the point is inside the rectangle or on its edge.</summary>
    public bool Contains(double x, double y) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY;

    /// <summary>True when the other rectangle is completely inside this one.</summary>
    public bool Contains(PlanRect other) =>
        other.MinX >= MinX && other.MaxX <= MaxX && other.MinY >= MinY && other.MaxY <= MaxY;

    /// <summary>
    ///     True when the rectangles overlap or touch. Touching counts as an overlap: the planner must
    ///     keep a real gap between a tag and an obstacle, not merely avoid a positive-area intersection.
    /// </summary>
    public bool IntersectsWith(PlanRect other) =>
        MaxX >= other.MinX && MinX <= other.MaxX && MaxY >= other.MinY && MinY <= other.MaxY;

    /// <summary>The rectangle expanded by <paramref name="margin" /> on every side.</summary>
    public PlanRect Inflate(double margin) =>
        new(MinX - margin, MinY - margin, MaxX + margin, MaxY + margin);

    /// <summary>The rectangle shifted by the given vector.</summary>
    public PlanRect Translate(double dx, double dy) =>
        new(MinX + dx, MinY + dy, MaxX + dx, MaxY + dy);

    /// <summary>The shortest distance from the point to the rectangle; zero inside or on the edge.</summary>
    public double DistanceTo(PlanPoint point)
    {
        var dx = point.X < MinX ? MinX - point.X : (point.X > MaxX ? point.X - MaxX : 0.0);
        var dy = point.Y < MinY ? MinY - point.Y : (point.Y > MaxY ? point.Y - MaxY : 0.0);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The shortest distance between the rectangles; zero when they overlap or touch.</summary>
    public double DistanceTo(PlanRect other)
    {
        if (IntersectsWith(other)) return 0.0;

        var dx = other.MinX > MaxX ? other.MinX - MaxX : (MinX > other.MaxX ? MinX - other.MaxX : 0.0);
        var dy = other.MinY > MaxY ? other.MinY - MaxY : (MinY > other.MaxY ? MinY - other.MaxY : 0.0);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>The area shared by the two rectangles, mm².</summary>
    public double OverlapArea(PlanRect other)
    {
        var width = Math.Min(MaxX, other.MaxX) - Math.Max(MinX, other.MinX);
        var height = Math.Min(MaxY, other.MaxY) - Math.Max(MinY, other.MinY);
        return width <= 0.0 || height <= 0.0 ? 0.0 : width * height;
    }

    /// <summary>Builds a rectangle from a centre and full size.</summary>
    public static PlanRect FromCenterSize(PlanPoint center, double width, double height) =>
        new(center.X - width / 2.0, center.Y - height / 2.0,
            center.X + width / 2.0, center.Y + height / 2.0);

    /// <inheritdoc />
    public override string ToString() =>
        FormattableString.Invariant($"[{MinX:F1}..{MaxX:F1}; {MinY:F1}..{MaxY:F1}]");
}
