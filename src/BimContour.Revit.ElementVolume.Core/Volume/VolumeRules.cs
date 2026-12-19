using System;
using System.Collections.Generic;
using System.Globalization;
using BimContour.Revit.ElementVolume.Core.Materials;

namespace BimContour.Revit.ElementVolume.Core.Volume;

/// <summary>
///     The calculation and comparison rules of the element volume: what counts, how the sum is
///     rounded, when the stored parameter value is close enough not to be rewritten, and how the
///     value is formatted in the table.
/// </summary>
public static class VolumeRules
{
    /// <summary>The number of cubic meters in one cubic foot — the internal Revit volume unit.</summary>
    public const double CubicMetersPerCubicFoot = 0.028316846592;

    /// <summary>The number of decimal places the computed volume is rounded to (0.001 m³).</summary>
    public const int VolumeDecimals = 3;

    /// <summary>
    ///     The smallest material volume that counts as reported by Revit, in cubic meters. An element
    ///     whose materials report no volume at all — a ramp, where Revit computes material areas but
    ///     not material volumes — gets its volume from the geometry instead.
    /// </summary>
    public const double MinimumReportedVolumeCubicMeters = 1e-9;

    /// <summary>
    ///     The write tolerance in cubic meters: a difference of up to 0.0005 m³ counts as the same
    ///     value, so a parameter already holding the computed volume is not rewritten on every run.
    /// </summary>
    public const double WriteToleranceCubicMeters = 0.0005;

    /// <summary>
    ///     Rounds the volume to <see cref="VolumeDecimals" /> decimal places, away from zero — a
    ///     value exactly halfway between two thousandths rounds up, as users expect from a
    ///     construction volume.
    /// </summary>
    /// <param name="volumeCubicMeters">The volume in cubic meters.</param>
    public static double Round(double volumeCubicMeters)
    {
        if (double.IsNaN(volumeCubicMeters) || double.IsInfinity(volumeCubicMeters)) return 0.0;

        return Math.Round(volumeCubicMeters, VolumeDecimals, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    ///     Sums the volumes of the materials that are not excluded as finishing and rounds the result
    ///     to <see cref="VolumeDecimals" />. Materials without a name are counted: a material the
    ///     plugin cannot identify is more likely structural than finishing.
    /// </summary>
    /// <param name="materials">The material name and its volume, in cubic meters.</param>
    /// <param name="filter">The exclusion rules.</param>
    public static double SumIncluded(
        IEnumerable<(string Name, double VolumeM3)> materials,
        MaterialNameFilter filter)
    {
        if (materials is null) throw new ArgumentNullException(nameof(materials));
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var sum = 0.0;
        foreach (var (name, volumeM3) in materials)
        {
            if (filter.IsExcluded(name)) continue;
            if (double.IsNaN(volumeM3) || double.IsInfinity(volumeM3)) continue;

            sum += volumeM3;
        }

        return Round(sum);
    }

    /// <summary>
    ///     Chooses the volume to write: the material-based sum when Revit reports material volumes,
    ///     the geometric volume of the element body otherwise. An element whose reported material
    ///     volumes are all excluded as finishing keeps a zero volume — its materials are known and
    ///     none of them counts. The geometric volume cannot be split by material, so the exclusions
    ///     do not apply to it.
    /// </summary>
    /// <param name="reportedMaterialVolumeCubicMeters">The sum of all material volumes, exclusions included.</param>
    /// <param name="includedMaterialVolumeCubicMeters">The sum of the material volumes that are not excluded.</param>
    /// <param name="geometricVolumeCubicMeters">The volume of the element solids.</param>
    public static double ChooseVolume(
        double reportedMaterialVolumeCubicMeters,
        double includedMaterialVolumeCubicMeters,
        double geometricVolumeCubicMeters)
    {
        var reported = IsUsable(reportedMaterialVolumeCubicMeters) ? reportedMaterialVolumeCubicMeters : 0.0;
        if (reported > MinimumReportedVolumeCubicMeters) return Round(includedMaterialVolumeCubicMeters);

        return Round(geometricVolumeCubicMeters);
    }

    /// <summary>Whether the value is a finite number a volume can be computed from.</summary>
    /// <param name="value">The value to check.</param>
    private static bool IsUsable(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    /// <summary>
    ///     Whether the parameter must be written: it has no value yet, or its current value differs
    ///     from the computed one by more than <paramref name="tolerance" />.
    /// </summary>
    /// <param name="oldValueCubicMeters">The current parameter value in cubic meters, or <see langword="null" /> when it is empty.</param>
    /// <param name="newValueCubicMeters">The computed volume in cubic meters.</param>
    /// <param name="tolerance">The tolerated difference in cubic meters.</param>
    public static bool NeedsWrite(
        double? oldValueCubicMeters,
        double newValueCubicMeters,
        double tolerance = WriteToleranceCubicMeters)
    {
        if (double.IsNaN(newValueCubicMeters) || double.IsInfinity(newValueCubicMeters)) return false;
        if (oldValueCubicMeters is null) return true;

        var oldValue = oldValueCubicMeters.Value;
        if (double.IsNaN(oldValue) || double.IsInfinity(oldValue)) return true;

        return Math.Abs(oldValue - newValueCubicMeters) > tolerance;
    }

    /// <summary>
    ///     Formats the volume for the table and the status line with exactly three decimal places,
    ///     using the invariant culture — the value is a number, not localized text.
    /// </summary>
    /// <param name="volumeCubicMeters">The volume in cubic meters.</param>
    public static string Format(double volumeCubicMeters)
        => volumeCubicMeters.ToString("0.000", CultureInfo.InvariantCulture);
}
