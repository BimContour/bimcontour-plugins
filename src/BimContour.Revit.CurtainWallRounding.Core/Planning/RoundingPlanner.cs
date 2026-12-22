using System;
using System.Collections.Generic;
using BimContour.Revit.CurtainWallRounding.Core.Rounding;

namespace BimContour.Revit.CurtainWallRounding.Core.Planning;

/// <summary>Turns the sampled curtain wall lengths into a rounding plan without touching Revit.</summary>
public static class RoundingPlanner
{
    /// <summary>Builds the rounding decision for every sampled curtain wall.</summary>
    /// <param name="samples">The curtain walls in scope, in display order.</param>
    /// <param name="direction">Whether the nearest, the upper or the lower multiple is wanted.</param>
    /// <returns>The plan with one row per sample, in the same order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="samples" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction" /> is not a defined value.</exception>
    public static RoundingPlan Plan(IReadOnlyList<CurtainWallLengthSample> samples, RoundingDirection direction)
    {
        if (samples is null) throw new ArgumentNullException(nameof(samples));
        if (direction is not (RoundingDirection.Nearest or RoundingDirection.Up or RoundingDirection.Down))
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Неизвестное направление округления.");

        var rows = new List<RoundingPlanRow>(samples.Count);
        foreach (var sample in samples)
        {
            if (sample is null) throw new ArgumentException("Список образцов содержит пустой элемент.", nameof(samples));

            var length = sample.LengthMillimeters;
            if (!sample.IsStraight)
            {
                rows.Add(Skipped(sample, length, RoundingSkipReason.NotStraight));
                continue;
            }

            if (double.IsNaN(length) || double.IsInfinity(length) || length < 0)
            {
                rows.Add(Skipped(sample, length, RoundingSkipReason.InvalidLength));
                continue;
            }

            var target = LengthRounding.Round(length, direction);
            if (target <= 0)
            {
                rows.Add(Skipped(sample, length, RoundingSkipReason.NonPositiveTarget));
                continue;
            }

            var action = Math.Abs(target - length) <= LengthRounding.ToleranceMillimeters
                ? RoundingAction.Unchanged
                : RoundingAction.Round;
            rows.Add(new RoundingPlanRow(sample.ElementId, sample.TypeName, sample.LevelName, length, target, action));
        }

        return new RoundingPlan(rows, direction);
    }

    private static RoundingPlanRow Skipped(CurtainWallLengthSample sample, double length, RoundingSkipReason reason) =>
        new(sample.ElementId, sample.TypeName, sample.LevelName, length, length, RoundingAction.Skip, reason);
}
