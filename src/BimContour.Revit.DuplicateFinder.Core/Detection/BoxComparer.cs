using System;
using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     Compares two axis-aligned boxes with a tolerance. A pair is a duplicate when, for every axis,
///     both the centre offset and the size difference stay within the tolerance. The horizontal size
///     comparison tries the two axis permutations, so an element turned by 90° around the vertical axis
///     (width and thickness swapped in the box) is still recognised as the same geometry; the centres
///     are always compared without permutation — a duplicate stands in the same place.
/// </summary>
public static class BoxComparer
{
    /// <summary>
    ///     Compares two boxes. <paramref name="tolerance" /> is in feet; a negative value behaves as
    ///     zero. Empty boxes never match; for them <see cref="BoxMatch.None" /> is returned.
    /// </summary>
    public static BoxMatch Compare(Bounds3 first, Bounds3 second, double tolerance)
    {
        if (first.IsEmpty || second.IsEmpty) return BoxMatch.None;

        var limit = tolerance > 0 ? tolerance : 0;
        var smallerVolume = Math.Min(first.Volume, second.Volume);
        var overlapRatio = smallerVolume > 0
            ? Math.Min(1.0, first.OverlapVolume(second) / smallerVolume)
            : 0;

        var direct = Measure(first, second, limit, swapHorizontalSizes: false);
        var swapped = Measure(first, second, limit, swapHorizontalSizes: true);
        var chosen = Choose(direct, swapped);

        return new BoxMatch(chosen.IsMatch, chosen.CenterDeviation, chosen.SizeDeviation, overlapRatio);
    }

    /// <summary>
    ///     Picks the better permutation: a matching one first, then the smaller deviation. The direct
    ///     order wins a tie, so the result is deterministic.
    /// </summary>
    private static Measurement Choose(Measurement direct, Measurement swapped)
    {
        if (direct.IsMatch && swapped.IsMatch) return direct.Severity <= swapped.Severity ? direct : swapped;
        if (direct.IsMatch) return direct;
        if (swapped.IsMatch) return swapped;
        return direct.Severity <= swapped.Severity ? direct : swapped;
    }

    private static Measurement Measure(Bounds3 first, Bounds3 second, double tolerance, bool swapHorizontalSizes)
    {
        var firstSize = first.Size;
        var secondSize = second.Size;
        var firstCenter = first.Center;
        var secondCenter = second.Center;

        // A 90° turn swaps width and thickness of the box, so only the sizes are permuted.
        var secondSizeX = swapHorizontalSizes ? secondSize.Y : secondSize.X;
        var secondSizeY = swapHorizontalSizes ? secondSize.X : secondSize.Y;

        var centerDeviation = Math.Max(
            Math.Abs(firstCenter.X - secondCenter.X),
            Math.Max(Math.Abs(firstCenter.Y - secondCenter.Y), Math.Abs(firstCenter.Z - secondCenter.Z)));

        var sizeDeviation = Math.Max(
            Math.Abs(firstSize.X - secondSizeX),
            Math.Max(Math.Abs(firstSize.Y - secondSizeY), Math.Abs(firstSize.Z - secondSize.Z)));

        return new Measurement(
            centerDeviation <= tolerance && sizeDeviation <= tolerance,
            centerDeviation,
            sizeDeviation);
    }

    private readonly struct Measurement
    {
        public Measurement(bool isMatch, double centerDeviation, double sizeDeviation)
        {
            IsMatch = isMatch;
            CenterDeviation = centerDeviation;
            SizeDeviation = sizeDeviation;
        }

        public bool IsMatch { get; }

        public double CenterDeviation { get; }

        public double SizeDeviation { get; }

        /// <summary>The larger of the two deviations: the smaller it is, the better the pair matches.</summary>
        public double Severity => Math.Max(CenterDeviation, SizeDeviation);
    }
}
