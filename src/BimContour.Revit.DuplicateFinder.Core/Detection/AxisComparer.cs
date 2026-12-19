using System;
using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     Compares two element axes with a tolerance. A pair is a duplicate when the axes are almost
///     parallel, pass within the tolerance and share at least <see cref="MinimumOverlapRatio" /> of the
///     shorter axis. This is the «элемент в элементе» case the boxes miss when the copy is sloped: two
///     beams of one line, one of them drawn at another elevation, overlap by their whole length while
///     their boxes differ far beyond the tolerance.
/// </summary>
public static class AxisComparer
{
    /// <summary>The largest angle between the axes of one duplicate, in degrees.</summary>
    public const double MaximumAngleDegrees = 2.0;

    /// <summary>The smallest shared part of the shorter axis that makes the pair a duplicate, from 0 to 1.</summary>
    public const double MinimumOverlapRatio = 0.8;

    private const double ClampTolerance = 1e-9;

    /// <summary>
    ///     Compares two axes. <paramref name="tolerance" /> is in feet; a negative value behaves as zero.
    ///     Missing axes never match; for them <see cref="AxisMatch.None" /> is returned.
    /// </summary>
    public static AxisMatch Compare(Axis3 first, Axis3 second, double tolerance)
    {
        if (first.IsEmpty || second.IsEmpty) return AxisMatch.None;

        var limit = tolerance > 0 ? tolerance : 0;
        var angle = AngleDegrees(first.Direction, second.Direction);
        var distance = SegmentDistance(first, second);
        var overlap = OverlapRatio(first, second);
        var isMatch = angle <= MaximumAngleDegrees && distance <= limit && overlap >= MinimumOverlapRatio;

        return new AxisMatch(isMatch, angle, distance, overlap);
    }

    /// <summary>The angle between two unit directions, in degrees; a reversed axis has the same angle.</summary>
    private static double AngleDegrees(Point3 firstDirection, Point3 secondDirection)
    {
        var cosine = Math.Abs(Dot(firstDirection, secondDirection));
        return Math.Acos(Math.Min(1.0, cosine)) * 180.0 / Math.PI;
    }

    /// <summary>
    ///     The smallest distance between the two segments (zero when they cross), computed over the
    ///     closest points of the segments, not of their infinite lines.
    /// </summary>
    private static double SegmentDistance(Axis3 first, Axis3 second)
    {
        var firstDirection = first.End - first.Start;
        var secondDirection = second.End - second.Start;
        var betweenStarts = first.Start - second.Start;

        var firstLengthSquared = Dot(firstDirection, firstDirection);
        var crossDot = Dot(firstDirection, secondDirection);
        var secondLengthSquared = Dot(secondDirection, secondDirection);
        var firstProjection = Dot(firstDirection, betweenStarts);
        var secondProjection = Dot(secondDirection, betweenStarts);

        var denominator = firstLengthSquared * secondLengthSquared - crossDot * crossDot;
        double firstNumerator;
        double secondNumerator;
        var firstScaleDivisor = denominator;
        var secondScaleDivisor = denominator;

        if (denominator < ClampTolerance)
        {
            // Parallel axes: the first segment starts the search, the second segment follows its own end.
            firstNumerator = 0;
            firstScaleDivisor = 1;
            secondNumerator = secondProjection;
            secondScaleDivisor = secondLengthSquared;
        }
        else
        {
            firstNumerator = crossDot * secondProjection - secondLengthSquared * firstProjection;
            secondNumerator = firstLengthSquared * secondProjection - crossDot * firstProjection;

            if (firstNumerator < 0)
            {
                firstNumerator = 0;
                secondNumerator = secondProjection;
                secondScaleDivisor = secondLengthSquared;
            }
            else if (firstNumerator > firstScaleDivisor)
            {
                firstNumerator = firstScaleDivisor;
                secondNumerator = secondProjection + crossDot;
                secondScaleDivisor = secondLengthSquared;
            }
        }

        if (secondNumerator < 0)
        {
            secondNumerator = 0;
            if (-firstProjection < 0)
            {
                firstNumerator = 0;
            }
            else if (-firstProjection > firstLengthSquared)
            {
                firstNumerator = firstScaleDivisor;
            }
            else
            {
                firstNumerator = -firstProjection;
                firstScaleDivisor = firstLengthSquared;
            }
        }
        else if (secondNumerator > secondScaleDivisor)
        {
            secondNumerator = secondScaleDivisor;
            if (-firstProjection + crossDot < 0)
            {
                firstNumerator = 0;
            }
            else if (-firstProjection + crossDot > firstLengthSquared)
            {
                firstNumerator = firstScaleDivisor;
            }
            else
            {
                firstNumerator = -firstProjection + crossDot;
                firstScaleDivisor = firstLengthSquared;
            }
        }

        var firstScale = Math.Abs(firstNumerator) < ClampTolerance ? 0 : firstNumerator / firstScaleDivisor;
        var secondScale = Math.Abs(secondNumerator) < ClampTolerance ? 0 : secondNumerator / secondScaleDivisor;
        var firstClosest = first.Start + firstDirection * firstScale;
        var secondClosest = second.Start + secondDirection * secondScale;

        return firstClosest.DistanceTo(secondClosest);
    }

    /// <summary>
    ///     The shared part of the shorter axis: both axes are projected onto the direction of the longer
    ///     one, and the overlap of the resulting intervals is divided by the shorter length.
    /// </summary>
    private static double OverlapRatio(Axis3 first, Axis3 second)
    {
        var reference = first.Length >= second.Length ? first : second;
        var direction = reference.Direction;

        var firstStart = Dot(first.Start, direction);
        var firstEnd = Dot(first.End, direction);
        var secondStart = Dot(second.Start, direction);
        var secondEnd = Dot(second.End, direction);

        var overlap = Math.Min(
            Math.Max(firstStart, firstEnd),
            Math.Max(secondStart, secondEnd)) - Math.Max(
            Math.Min(firstStart, firstEnd),
            Math.Min(secondStart, secondEnd));

        if (overlap <= 0) return 0;

        return Math.Min(1.0, overlap / Math.Min(first.Length, second.Length));
    }

    private static double Dot(Point3 first, Point3 second) =>
        first.X * second.X + first.Y * second.Y + first.Z * second.Z;
}
