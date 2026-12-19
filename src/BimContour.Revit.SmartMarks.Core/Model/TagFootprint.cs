using System;
using BimContour.Revit.SmartMarks.Core.Geometry;

namespace BimContour.Revit.SmartMarks.Core.Model;

/// <summary>
///     The visible head of a room tag: its size and the offset of its centre from <c>TagHeadPosition</c>.
///     Many families put the anchor on the edge of the text, so the offset is not zero; the planner must
///     use the real visible rectangle, otherwise a tag that looks free still covers an element.
/// </summary>
public sealed class TagFootprint
{
    /// <summary>Creates a footprint.</summary>
    public TagFootprint(double width, double height, double offsetX = 0.0, double offsetY = 0.0)
    {
        if (width <= 0.0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0.0) throw new ArgumentOutOfRangeException(nameof(height));

        Width = width;
        Height = height;
        OffsetX = offsetX;
        OffsetY = offsetY;
    }

    /// <summary>The visible head width, mm.</summary>
    public double Width { get; }

    /// <summary>The visible head height, mm.</summary>
    public double Height { get; }

    /// <summary>The horizontal offset of the head centre from the tag anchor, mm.</summary>
    public double OffsetX { get; }

    /// <summary>The vertical offset of the head centre from the tag anchor, mm.</summary>
    public double OffsetY { get; }

    /// <summary>The half diagonal of the head rectangle, mm.</summary>
    public double HalfDiagonal => Math.Sqrt(Width * Width + Height * Height) / 2.0;

    /// <summary>The head rectangle for a tag whose anchor is at <paramref name="head" />.</summary>
    public PlanRect At(PlanPoint head) =>
        PlanRect.FromCenterSize(new PlanPoint(head.X + OffsetX, head.Y + OffsetY), Width, Height);
}
