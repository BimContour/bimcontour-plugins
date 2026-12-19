using System;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     Compares the geometry fingerprints of a matched element pair. The comparison is independent
///     of parameters: it looks only at the bounds and the volume, so a change of a parameter that
///     does not reshape the element is not reported, and a reshape is reported even when every
///     parameter stayed the same.
/// </summary>
public static class GeometryComparer
{
    /// <summary>
    ///     The default linear tolerance, millimetres: every bounds coordinate of the two models may
    ///     differ by up to this value and still count as equal.
    /// </summary>
    public const double DefaultToleranceMillimeters = 1.0;

    /// <summary>
    ///     The relative volume tolerance: the volumes may differ by up to this fraction of the larger
    ///     one. It ignores the numeric noise of Revit's geometry calculation while still catching a
    ///     real reshape inside unchanged bounds — an opening or a cut.
    /// </summary>
    public const double RelativeVolumeTolerance = 0.001;

    /// <summary>The smallest volume difference that is ever reported, cubic metres (one cubic millimetre).</summary>
    private const double MinimumVolumeToleranceCubicMeters = 1e-9;

    /// <summary>
    ///     Compares the fingerprints of a matched pair. Two elements without a geometric
    ///     representation are equal; a representation that appeared or disappeared is a change.
    /// </summary>
    /// <param name="original">The fingerprint in the old model; <see langword="null" /> when it was not read.</param>
    /// <param name="modified">The fingerprint in the new model; <see langword="null" /> when it was not read.</param>
    /// <param name="toleranceMillimeters">
    ///     The linear tolerance of the bounds, millimetres; a negative value is treated as zero.
    /// </param>
    /// <returns>The comparison state of the pair.</returns>
    public static GeometryState Compare(
        ElementGeometry? original,
        ElementGeometry? modified,
        double toleranceMillimeters = DefaultToleranceMillimeters)
    {
        if (original is null || modified is null) return GeometryState.Unavailable;

        if (!original.HasGeometry && !modified.HasGeometry) return GeometryState.Equal;
        if (!original.HasGeometry || !modified.HasGeometry) return GeometryState.Changed;

        var tolerance = toleranceMillimeters > 0 ? toleranceMillimeters : 0;

        return BoundsDiffer(original.Bounds, modified.Bounds, tolerance)
               || VolumeDiffers(original.VolumeCubicMeters, modified.VolumeCubicMeters)
            ? GeometryState.Changed
            : GeometryState.Equal;
    }

    private static bool BoundsDiffer(GeometryBounds original, GeometryBounds modified, double tolerance)
    {
        return Math.Abs(original.MinX - modified.MinX) > tolerance
               || Math.Abs(original.MinY - modified.MinY) > tolerance
               || Math.Abs(original.MinZ - modified.MinZ) > tolerance
               || Math.Abs(original.MaxX - modified.MaxX) > tolerance
               || Math.Abs(original.MaxY - modified.MaxY) > tolerance
               || Math.Abs(original.MaxZ - modified.MaxZ) > tolerance;
    }

    private static bool VolumeDiffers(double original, double modified)
    {
        var reference = Math.Max(Math.Abs(original), Math.Abs(modified));
        var tolerance = Math.Max(MinimumVolumeToleranceCubicMeters, reference * RelativeVolumeTolerance);

        return Math.Abs(original - modified) > tolerance;
    }
}
