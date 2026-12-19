using System;
using System.Collections.Generic;

namespace BimContour.Revit.ElementLength.Core.Sections;

/// <summary>
///     One group of elements with approximately equal section geometry: the key with its averaged
///     sizes, the member elements and the masses — the calculated reference per running meter
///     (area × density), the total mass of the members (sum of the per-element volumes × density)
///     and the value the user assigns from the documentation.
/// </summary>
public sealed class SectionGroup
{
    /// <summary>The default density of structural steel, in kg/m³; every group starts with it and the user can override it per group.</summary>
    public const double SteelDensityKgPerCubicMeter = 7850.0;

    public SectionGroup(
        SectionGroupKey key,
        double widthMm,
        double heightMm,
        double areaMm2,
        double totalVolumeMm3,
        double totalLengthMm,
        IReadOnlyList<long> elementIds)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        WidthMm = widthMm;
        HeightMm = heightMm;
        AreaMm2 = areaMm2;
        TotalVolumeMm3 = totalVolumeMm3;
        TotalLengthMm = totalLengthMm;
        ElementIds = elementIds ?? throw new ArgumentNullException(nameof(elementIds));
        Count = elementIds.Count;
    }

    public SectionGroupKey Key { get; }

    /// <summary>The mean section width of the members, in millimeters.</summary>
    public double WidthMm { get; }

    /// <summary>The mean section height of the members, in millimeters.</summary>
    public double HeightMm { get; }

    /// <summary>The mean section area of the members, in mm².</summary>
    public double AreaMm2 { get; }

    /// <summary>The sum of the members' solid volumes, in mm³ — the basis of the mass-by-density.</summary>
    public double TotalVolumeMm3 { get; }

    /// <summary>The sum of the members' axis lengths, in millimeters — the basis of the mass-by-length.</summary>
    public double TotalLengthMm { get; }

    public int Count { get; }

    public IReadOnlyList<long> ElementIds { get; }

    /// <summary>
    ///     The density the masses are computed with, in kg/m³. Starts at
    ///     <see cref="SteelDensityKgPerCubicMeter" />; the «Плотность» column edits it per group.
    /// </summary>
    public double DensityKgPerCubicMeter { get; set; } = SteelDensityKgPerCubicMeter;

    /// <summary>The reference mass of one running meter: area × density.</summary>
    public double CalculatedMassPerMeterKg => AreaMm2 * DensityKgPerCubicMeter / 1_000_000.0;

    /// <summary>
    ///     The total mass of the group's elements, in kg: the sum of the per-element volumes
    ///     (each = solid volume × density), i.e. total volume × density.
    /// </summary>
    public double TotalMassKg => TotalVolumeMm3 * DensityKgPerCubicMeter / 1_000_000_000.0;

    /// <summary>
    ///     The mass of the group's elements by running meter, in kg: the assigned mass per meter
    ///     (the value that gets written to the parameter) times the sum of the member lengths.
    ///     Without an assigned value it falls back to the calculated per-meter mass
    ///     (area × density) — then the two mass variants differ only by the within-group
    ///     geometry variation, so a large gap between them points at a mismatched value.
    /// </summary>
    public double MassByLengthKg => (MassPerMeterValue ?? CalculatedMassPerMeterKg) * TotalLengthMm / 1000.0;

    /// <summary>
    ///     The mass per running meter the user assigned from the documentation; <see langword="null" />
    ///     until a value is entered.
    /// </summary>
    public double? MassPerMeterValue { get; set; }

    /// <summary>
    ///     Merges this group with another into one: the combined members, the averages weighted by
    ///     count (the density included), the summed volumes, and a key recomputed from the averages.
    ///     The assigned mass survives only when both groups carried the same value.
    /// </summary>
    public SectionGroup MergeWith(SectionGroup other)
    {
        if (other is null) throw new ArgumentNullException(nameof(other));

        var totalCount = Count + other.Count;
        var widthMm = (WidthMm * Count + other.WidthMm * other.Count) / totalCount;
        var heightMm = (HeightMm * Count + other.HeightMm * other.Count) / totalCount;
        var areaMm2 = (AreaMm2 * Count + other.AreaMm2 * other.Count) / totalCount;
        var density = (DensityKgPerCubicMeter * Count + other.DensityKgPerCubicMeter * other.Count) / totalCount;
        var totalVolumeMm3 = TotalVolumeMm3 + other.TotalVolumeMm3;
        var totalLengthMm = TotalLengthMm + other.TotalLengthMm;

        var elementIds = new List<long>(totalCount);
        elementIds.AddRange(ElementIds);
        elementIds.AddRange(other.ElementIds);

        var merged = new SectionGroup(new SectionGroupKey(widthMm, heightMm, areaMm2), widthMm, heightMm, areaMm2, totalVolumeMm3, totalLengthMm, elementIds)
        {
            DensityKgPerCubicMeter = density
        };
        if (MassPerMeterValue.HasValue && other.MassPerMeterValue == MassPerMeterValue)
            merged.MassPerMeterValue = MassPerMeterValue;

        return merged;
    }
}
