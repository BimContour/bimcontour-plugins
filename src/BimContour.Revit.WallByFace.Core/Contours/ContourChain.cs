using System;
using System.Collections.Generic;

namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>
///     An open chain of wall axes: the walls are connected one after another, but the chain has at
///     least one free end and therefore cannot become a contour.
/// </summary>
public sealed class ContourChain
{
    /// <summary>Creates the chain.</summary>
    /// <param name="segments">The ordered segments of the chain; at least one segment.</param>
    public ContourChain(IReadOnlyList<LoopSegment> segments)
    {
        if (segments is null) throw new ArgumentNullException(nameof(segments));
        if (segments.Count == 0) throw new ArgumentException("Цепочка не может быть пустой.", nameof(segments));

        Segments = segments;

        var length = 0.0;
        foreach (var segment in segments) length += segment.Curve.Length;
        Length = length;
    }

    /// <summary>The ordered segments of the chain.</summary>
    public IReadOnlyList<LoopSegment> Segments { get; }

    /// <summary>The total length of the chain, feet.</summary>
    public double Length { get; }
}
