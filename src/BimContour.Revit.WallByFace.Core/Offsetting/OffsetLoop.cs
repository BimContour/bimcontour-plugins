using System;
using System.Collections.Generic;
using BimContour.Revit.WallByFace.Core.Contours;

namespace BimContour.Revit.WallByFace.Core.Offsetting;

/// <summary>
///     The offset contour: one offset curve per source contour segment, trimmed so that the neighbouring
///     curves meet exactly, in the traversal order of the source contour.
/// </summary>
public sealed class OffsetLoop
{
    /// <summary>Creates the offset contour.</summary>
    /// <param name="sourceLoop">The contour the offsets are derived from.</param>
    /// <param name="segments">The offset segments, in the source contour order.</param>
    public OffsetLoop(ContourLoop sourceLoop, IReadOnlyList<OffsetSegment> segments)
    {
        SourceLoop = sourceLoop ?? throw new ArgumentNullException(nameof(sourceLoop));
        if (segments is null) throw new ArgumentNullException(nameof(segments));
        if (segments.Count == 0) throw new ArgumentException("Смещённый контур не может быть пустым.", nameof(segments));

        Segments = segments;

        var length = 0.0;
        foreach (var segment in segments) length += segment.Curve.Length;
        Length = length;
    }

    /// <summary>The contour the offsets are derived from.</summary>
    public ContourLoop SourceLoop { get; }

    /// <summary>The offset segments, in the source contour order.</summary>
    public IReadOnlyList<OffsetSegment> Segments { get; }

    /// <summary>The total length of the offset contour, feet.</summary>
    public double Length { get; }
}
