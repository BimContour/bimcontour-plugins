using System;
using System.Collections.Generic;

namespace BimContour.Revit.ElementLength.Core.Sections;

/// <summary>
///     The health status of one section group, from the most actionable flag down — the order
///     matches the priority in which <see cref="SectionHealthCheck.CheckAll" /> reports them.
/// </summary>
public enum SectionHealthStatus
{
    /// <summary>No suspicious values.</summary>
    Ok,

    /// <summary>The assigned mass per meter deviates from the calculated reference (area × density).</summary>
    SuspiciousAssignedMass,

    /// <summary>The two mass totals of the group (by length and by density) disagree.</summary>
    MassTotalsMismatch,

    /// <summary>The calculated mass per meter is an outlier among the groups of the model.</summary>
    AtypicalCalculatedMass
}

/// <summary>The outcome of the health check for one group.</summary>
public sealed class SectionHealthResult
{
    public SectionHealthResult(SectionHealthStatus status, double deviationRatio = 0.0, double zScore = 0.0)
    {
        Status = status;
        DeviationRatio = deviationRatio;
        ZScore = zScore;
    }

    public SectionHealthStatus Status { get; }

    /// <summary>
    ///     How the suspicious value relates to its reference: the assigned mass divided by the
    ///     calculated mass, the larger mass total divided by the smaller one, or the calculated
    ///     mass divided by the model median. A value below 1 means «below the reference».
    /// </summary>
    public double DeviationRatio { get; }

    /// <summary>
    ///     The robust z-score of the calculated mass (only for
    ///     <see cref="SectionHealthStatus.AtypicalCalculatedMass" />); positive infinity when the
    ///     groups agree exactly on the median and this group deviates from the consensus.
    /// </summary>
    public double ZScore { get; }
}

/// <summary>
///     The health check over the section groups — the RevitQTO practice of flagging values that
///     deviate from the typical ones, so the user reviews them before writing. Three checks per
///     group, the first hit wins:
///     <list type="number">
///         <item>
///             the assigned mass against the calculated reference — catches a wrong value from the
///             documentation, including unit mistakes (tonnes per meter instead of kg/m);
///         </item>
///         <item>
///             the two mass totals of the group against each other — catches a section that
///             disagrees with the member geometry (a non-prismatic or wrongly grouped profile);
///         </item>
///         <item>
///             the calculated mass against the model median with the robust z-score (median and
///             MAD, so a single heavy profile cannot skew the reference) — catches a profile that
///             does not belong to the typical material of the model.
///         </item>
///     </list>
/// </summary>
public static class SectionHealthCheck
{
    /// <summary>The deviation that flags the ratio-based checks: 25 % in either direction.</summary>
    public const double SuspiciousDeviationRatio = 1.25;

    /// <summary>The robust z-score that flags the atypical-mass check.</summary>
    public const double AtypicalZScoreThreshold = 3.5;

    /// <summary>The atypical check needs at least this many groups — the median of fewer is noise.</summary>
    public const int AtypicalMinGroupCount = 5;

    /// <summary>Runs every check and returns one result per group, in the input order.</summary>
    public static IReadOnlyList<SectionHealthResult> CheckAll(IReadOnlyList<SectionGroup> groups)
    {
        if (groups is null) throw new ArgumentNullException(nameof(groups));

        var atypical = ComputeAtypicalScores(groups);
        var results = new SectionHealthResult[groups.Count];

        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];

            if (group.MassPerMeterValue.HasValue && group.CalculatedMassPerMeterKg > 0.0)
            {
                var ratio = group.MassPerMeterValue.Value / group.CalculatedMassPerMeterKg;
                if (Deviates(ratio))
                {
                    results[index] = new SectionHealthResult(SectionHealthStatus.SuspiciousAssignedMass, ratio);
                    continue;
                }
            }

            var byLength = group.MassByLengthKg;
            var byDensity = group.TotalMassKg;
            if (byLength > 0.0 && byDensity > 0.0)
            {
                var ratio = Math.Max(byLength, byDensity) / Math.Min(byLength, byDensity);
                if (ratio > SuspiciousDeviationRatio)
                {
                    results[index] = new SectionHealthResult(SectionHealthStatus.MassTotalsMismatch, ratio);
                    continue;
                }
            }

            results[index] = atypical.TryGetValue(group, out var score) && IsAtypical(score)
                ? new SectionHealthResult(SectionHealthStatus.AtypicalCalculatedMass, score.Ratio, score.Z)
                : new SectionHealthResult(SectionHealthStatus.Ok);
        }

        return results;
    }

    private static bool Deviates(double ratio) =>
        ratio > SuspiciousDeviationRatio || ratio < 1.0 / SuspiciousDeviationRatio;

    private static bool IsAtypical(AtypicalScore score) =>
        double.IsInfinity(score.Z) || Math.Abs(score.Z) > AtypicalZScoreThreshold;

    /// <summary>
    ///     The robust z-score of every group's calculated mass: z = 0.6745 · (x − median) / MAD,
    ///     where MAD is the median absolute deviation. When the groups agree exactly on the median
    ///     (MAD = 0), any value that differs from it gets a positive-infinity score — a deviation
    ///     from a unanimous consensus cannot be measured in units of spread.
    /// </summary>
    private static Dictionary<SectionGroup, AtypicalScore> ComputeAtypicalScores(IReadOnlyList<SectionGroup> groups)
    {
        var scores = new Dictionary<SectionGroup, AtypicalScore>();
        if (groups.Count < AtypicalMinGroupCount) return scores;

        var masses = new double[groups.Count];
        for (var index = 0; index < groups.Count; index++)
            masses[index] = groups[index].CalculatedMassPerMeterKg;

        var median = Median(masses);
        if (median <= 0.0) return scores;

        var mad = MedianAbsoluteDeviation(masses, median);
        if (mad > 0.0)
        {
            for (var index = 0; index < groups.Count; index++)
            {
                scores[groups[index]] = new AtypicalScore(
                    masses[index] / median,
                    0.6745 * (masses[index] - median) / mad);
            }
        }
        else
        {
            for (var index = 0; index < groups.Count; index++)
            {
                var ratio = masses[index] / median;
                scores[groups[index]] = ratio == 1.0
                    ? new AtypicalScore(1.0, 0.0)
                    : new AtypicalScore(ratio, double.PositiveInfinity);
            }
        }

        return scores;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        var middle = values.Length / 2;
        return values.Length % 2 == 1
            ? values[middle]
            : (values[middle - 1] + values[middle]) / 2.0;
    }

    private static double MedianAbsoluteDeviation(double[] values, double median)
    {
        var deviations = new double[values.Length];
        for (var index = 0; index < values.Length; index++)
            deviations[index] = Math.Abs(values[index] - median);
        return Median(deviations);
    }

    private readonly struct AtypicalScore
    {
        public AtypicalScore(double ratio, double z)
        {
            Ratio = ratio;
            Z = z;
        }

        /// <summary>The calculated mass divided by the model median.</summary>
        public double Ratio { get; }

        /// <summary>The robust z-score; positive infinity for a consensus deviation.</summary>
        public double Z { get; }
    }
}
