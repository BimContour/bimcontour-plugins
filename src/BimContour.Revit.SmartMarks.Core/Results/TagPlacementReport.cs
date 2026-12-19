using System;
using System.Collections.Generic;
using System.Globalization;
using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Placement;

namespace BimContour.Revit.SmartMarks.Core.Results;

/// <summary>
///     Turns placements into table rows and the run summary. Kept in the domain so the wording is unit
///     tested once and the view model stays a thin feed.
/// </summary>
public static class TagPlacementReport
{
    /// <summary>Builds the result for the given placements, preserving their order.</summary>
    public static TagLayoutResult Create(IReadOnlyList<TagPlacement> placements)
    {
        if (placements is null) throw new ArgumentNullException(nameof(placements));

        var rows = new List<TagPlacementRow>(placements.Count);
        var free = 0;
        var outside = 0;
        var neighbor = 0;
        var overlap = 0;
        var skipped = 0;

        for (var index = 0; index < placements.Count; index++)
        {
            var placement = placements[index];
            switch (placement.Kind)
            {
                case TagPlacementKind.Inside:
                    free++;
                    break;
                case TagPlacementKind.OutsideLeader:
                case TagPlacementKind.OutsideWithoutLeader:
                    outside++;
                    break;
                case TagPlacementKind.NeighborLeader:
                    neighbor++;
                    break;
                case TagPlacementKind.InsideWithOverlap:
                    overlap++;
                    break;
                case TagPlacementKind.Skipped:
                    skipped++;
                    break;
            }

            rows.Add(new TagPlacementRow(
                index + 1,
                placement.Room.Number,
                placement.Room.Name,
                StatusLabel(placement),
                PositionText(placement.Head),
                ClearanceText(placement),
                LeaderText(placement),
                placement.Note,
                placement.Room.ElementId,
                placement.Kind));
        }

        var summary = string.Format(
            CultureInfo.InvariantCulture,
            "Обработано {0} помещений: свободно {1}, снаружи {2}, в соседнем {3}, с пересечениями {4}, без места {5}.",
            placements.Count, free, outside, neighbor, overlap, skipped);

        return new TagLayoutResult(placements, rows, summary, free, outside, neighbor, overlap, skipped);
    }

    /// <summary>The Russian status label for a placement.</summary>
    public static string StatusLabel(TagPlacement placement)
    {
        if (placement is null) throw new ArgumentNullException(nameof(placement));

        return placement.Kind switch
        {
            TagPlacementKind.Inside => "Свободно",
            TagPlacementKind.OutsideLeader => "Снаружи, с выноской",
            TagPlacementKind.OutsideWithoutLeader => "Снаружи, без выноски",
            TagPlacementKind.NeighborLeader => "В соседнем помещении",
            TagPlacementKind.InsideWithOverlap => placement.ObstacleCount > 0
                ? $"Пересечения: {placement.ObstacleCount}"
                : "С пересечением марки",
            TagPlacementKind.Skipped => "Нет места",
            _ => "Не размещено"
        };
    }

    private static string PositionText(PlanPoint point) =>
        string.Format(CultureInfo.InvariantCulture, "{0:F0}; {1:F0}", point.X, point.Y);

    private static string ClearanceText(TagPlacement placement) =>
        placement.Kind == TagPlacementKind.Skipped
            ? "—"
            : string.Format(CultureInfo.InvariantCulture, "{0:F0} мм", placement.ClearanceMillimeters);

    private static string LeaderText(TagPlacement placement) =>
        placement.Leader is null
            ? "—"
            : string.Format(CultureInfo.InvariantCulture, "{0:F0} мм", placement.Leader.LengthMillimeters);
}
