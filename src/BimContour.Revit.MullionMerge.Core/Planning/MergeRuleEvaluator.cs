using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.MullionMerge.Core.Definitions;

namespace BimContour.Revit.MullionMerge.Core.Planning;

/// <summary>
///     Finds at most one interior horizontal grid line of a single-bay curtain wall whose adjacent
///     panels and horizontal mullion match the configured type triple.
/// </summary>
public sealed class MergeRuleEvaluator
{
    private const string NoInteriorLinesReason = "Нет внутренних горизонтальных линий сетки.";
    private const string NoTypePairReason = "Нет горизонтальной линии между панелями нужных типов.";
    private const string SegmentMismatchReason = "Число сегментов линии не совпадает с числом смежных панелей.";
    private const string MultiBayDisabledReason = "Многопролитные линии отключены в настройках.";
    private const string NoMullionReason = "На подходящей линии нет импоста нужного типа.";
    private const string OtherMullionReason = "На подходящей линии есть импосты другого типа.";
    private const string MultipleMatchesReason = "Найдено несколько подходящих линий — операция неоднозначна.";

    public MergeDecision Evaluate(CurtainWallSnapshot wall, MergeRule rule, double toleranceMm)
    {
        if (wall is null) throw new ArgumentNullException(nameof(wall));
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        if (toleranceMm < 0) throw new ArgumentOutOfRangeException(nameof(toleranceMm));

        var horizontalInteriorLines = wall.GridLines
            .Where(line => IsHorizontal(line, toleranceMm) && IsInterior(wall, line, toleranceMm))
            .OrderBy(line => line.Elevation)
            .ToList();

        if (horizontalInteriorLines.Count == 0) return Skip(NoInteriorLinesReason);

        var candidates = new List<MergeCandidate>();
        var issue = NoTypePairReason;
        foreach (var line in horizontalInteriorLines)
        {
            var lowerPanels = wall.Panels
                .Where(panel => panel.MaxZ <= line.Elevation + toleranceMm
                                && panel.MaxZ >= line.Elevation - MergeDefaults.PanelAdjacencyGapMm
                                && panel.MinZ < line.Elevation - toleranceMm)
                .OrderBy(panel => panel.Id)
                .ToList();
            var upperPanels = wall.Panels
                .Where(panel => panel.MinZ >= line.Elevation - toleranceMm
                                && panel.MinZ <= line.Elevation + MergeDefaults.PanelAdjacencyGapMm
                                && panel.MaxZ > line.Elevation + toleranceMm)
                .OrderBy(panel => panel.Id)
                .ToList();

            if (lowerPanels.Count == 0 || upperPanels.Count == 0) continue;
            var growsUp = lowerPanels.All(panel => MatchesAny(panel.TypeName, rule.LowerPanelTypePatterns))
                && upperPanels.All(panel => MatchesAny(panel.TypeName, rule.UpperPanelTypePatterns));
            var growsDown = lowerPanels.All(panel => MatchesAny(panel.TypeName, rule.UpperPanelTypePatterns))
                && upperPanels.All(panel => MatchesAny(panel.TypeName, rule.LowerPanelTypePatterns));
            if (!growsUp && !growsDown) continue;
            var direction = growsUp ? MergeDirection.Up : MergeDirection.Down;

            if (line.SkippedSegmentCount > 0
                || line.ExistingSegmentCount != lowerPanels.Count
                || line.ExistingSegmentCount != upperPanels.Count)
            {
                issue = SegmentMismatchReason;
                continue;
            }

            if (!rule.AllowMultiBay && line.ExistingSegmentCount != 1)
            {
                issue = MultiBayDisabledReason;
                continue;
            }

            var mullionsAtLine = wall.Mullions
                .Where(mullion => IsOnLine(mullion, line.Elevation, toleranceMm))
                .ToList();
            if (mullionsAtLine.Count == 0)
            {
                issue = NoMullionReason;
                continue;
            }

            if (!mullionsAtLine.All(mullion => MatchesAny(mullion.TypeName, rule.MullionTypePatterns)))
            {
                issue = OtherMullionReason;
                continue;
            }

            candidates.Add(new MergeCandidate(
                wall.WallId,
                line.Id,
                line.Elevation,
                lowerPanels.Select(panel => panel.Id).ToArray(),
                upperPanels.Select(panel => panel.Id).ToArray(),
                mullionsAtLine.Select(mullion => mullion.Id).ToArray(),
                direction));
        }

        if (candidates.Count == 1) return new MergeDecision(candidates[0], string.Empty);
        if (candidates.Count > 1) return Skip(MultipleMatchesReason);
        return Skip(issue);
    }

    private static bool IsHorizontal(GridLineSnapshot line, double toleranceMm)
        => Math.Abs(line.StartZ - line.EndZ) <= toleranceMm;

    private static bool IsInterior(CurtainWallSnapshot wall, GridLineSnapshot line, double toleranceMm)
        => line.Elevation > wall.MinZ + toleranceMm && line.Elevation < wall.MaxZ - toleranceMm;

    private static bool IsOnLine(MullionSnapshot mullion, double elevation, double toleranceMm)
        => mullion.Length > toleranceMm
           && Math.Abs(mullion.StartZ - elevation) <= toleranceMm
           && Math.Abs(mullion.EndZ - elevation) <= toleranceMm;

    private static bool IsNear(double value, double reference, double toleranceMm)
        => Math.Abs(value - reference) <= toleranceMm;

    private static bool MatchesAny(string actual, IReadOnlyList<string> patterns)
        => patterns.Any(pattern => TypePatternMatcher.Matches(actual, pattern));

    private static MergeDecision Skip(string reason) => new(null, reason);
}
