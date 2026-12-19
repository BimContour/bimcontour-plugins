using System;
using System.Collections.Generic;
using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>
///     A closed contour assembled from the plan axes of the source walls. The segments are ordered along
///     the traversal and normalized counter-clockwise, so the interior of the contour is always to the
///     left of every segment.
/// </summary>
public sealed class ContourLoop
{
    /// <summary>Creates the contour.</summary>
    /// <param name="segments">The ordered closed chain of the contour segments; at least one segment.</param>
    public ContourLoop(IReadOnlyList<LoopSegment> segments)
    {
        if (segments is null) throw new ArgumentNullException(nameof(segments));
        if (segments.Count == 0) throw new ArgumentException("Контур не может быть пустым.", nameof(segments));

        Segments = segments;

        var length = 0.0;
        var area = 0.0;
        foreach (var segment in segments)
        {
            length += segment.Curve.Length;
            area += SignedAreaContribution(segment.Curve);
        }

        Length = length;
        SignedArea = area;
    }

    /// <summary>The ordered segments of the contour.</summary>
    public IReadOnlyList<LoopSegment> Segments { get; }

    /// <summary>The number of segments.</summary>
    public int Count => Segments.Count;

    /// <summary>The total length of the contour, feet.</summary>
    public double Length { get; }

    /// <summary>
    ///     The signed area enclosed by the contour, square feet. It is positive for a normalized
    ///     counter-clockwise contour; arcs contribute their exact sector area.
    /// </summary>
    public double SignedArea { get; }

    /// <summary>Builds the counter-clockwise version of the contour.</summary>
    public ContourLoop AsCounterClockwise()
    {
        if (SignedArea >= 0.0) return this;

        var reversed = new List<LoopSegment>(Segments.Count);
        for (var index = Segments.Count - 1; index >= 0; index--)
        {
            var segment = Segments[index];
            reversed.Add(new LoopSegment(segment.Source, segment.Curve.Reversed()));
        }

        return new ContourLoop(reversed);
    }

    private static double SignedAreaContribution(PlanCurve curve)
    {
        switch (curve)
        {
            case PlanLine line:
                return (line.Start.X * line.End.Y - line.End.X * line.Start.Y) / 2.0;
            case PlanArc arc:
                var startAngle = arc.StartAngle;
                var endAngle = startAngle + arc.SweepAngle;
                var sweep = endAngle - startAngle;
                var sector = arc.Radius * arc.Radius * sweep;
                var shift = arc.Radius * (
                    arc.Center.X * (Math.Sin(endAngle) - Math.Sin(startAngle)) -
                    arc.Center.Y * (Math.Cos(endAngle) - Math.Cos(startAngle)));
                return (sector + shift) / 2.0;
            default:
                throw new InvalidOperationException(
                    $"Неподдерживаемая кривая контура: {curve.Kind}.");
        }
    }
}
