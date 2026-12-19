using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Contours;
using BimContour.Revit.SmartContour.Core.Crop;
using BimContour.Revit.SmartContour.Core.Geometry;
using BimContour.Revit.SmartContour.Core.Union;

namespace BimContour.Revit.SmartContour.Core.Results;

/// <summary>
///     Converts the pure contour results into the table rows and the one-line summary. One row per
///     merged line keeps the table readable on large plans; the crop contour is a single walk, so its
///     rows are the polygon edges.
/// </summary>
public static class ContourResultFactory
{
    private const double SquareFeetPerSquareMeter = 0.09290304;

    /// <summary>Builds the crop run result; an empty contour becomes a failed result with the reason.</summary>
    public static ContourRunResult ForCrop(
        RectilinearContourResult contour,
        int elementCount,
        int roomCount)
    {
        if (contour is null) throw new ArgumentNullException(nameof(contour));

        if (contour.IsEmpty)
            return ContourRunResult.Empty(
                ContourMode.ViewCrop,
                "Контур обрезки не построен: на виде не найдено содержимого или контур вырожден.");

        var rows = new List<ContourRow>(contour.Points.Count);
        for (var index = 0; index < contour.Points.Count; index++)
        {
            var start = contour.Points[index];
            var end = contour.Points[(index + 1) % contour.Points.Count];
            rows.Add(new ContourRow(
                rows.Count + 1,
                ContourRowKind.Perimeter,
                SmartContourUnits.FeetToMillimeters(start.DistanceTo(end)),
                ContourText.FormatPoint(start),
                ContourText.FormatPoint(end),
                "—",
                "Периметр"));
        }

        var summary = ContourText.CropSummary(
            elementCount,
            roomCount,
            contour.Points.Count,
            contour.Area,
            contour.UsedBoundingRectangleFallback);

        return new ContourRunResult(
            ContourMode.ViewCrop,
            rows,
            summary,
            false,
            elementCount,
            roomCount,
            contour.Points.Count,
            contour.Area * SquareFeetPerSquareMeter,
            0,
            0);
    }

    /// <summary>Builds the floor union run result; a union without a perimeter becomes a failed result.</summary>
    public static ContourRunResult ForUnion(
        PlanUnionResult union,
        int floorCount,
        bool includeInnerEdges)
    {
        if (union is null) throw new ArgumentNullException(nameof(union));

        if (!union.HasContour)
            return ContourRunResult.Empty(
                ContourMode.FloorUnion,
                "Контур перекрытий не построен: не найдено перекрытий или их контуры не сшиваются в замкнутый обход.");

        var rows = new List<ContourRow>();
        AddGroups(rows, union.PerimeterGroups, ContourRowKind.Perimeter);
        AddGroups(rows, union.HoleGroups, ContourRowKind.Hole);
        if (includeInnerEdges) AddGroups(rows, union.InnerGroups, ContourRowKind.InnerEdge);

        var vertexCount = 0;
        foreach (var walk in union.Walks) vertexCount += walk.Vertices.Count;

        var summary = ContourText.UnionSummary(
            floorCount,
            union.Walks.Count,
            union.PerimeterGroups.Count,
            union.HoleGroups.Count,
            union.InnerGroups.Count,
            union.AreaSquareFeet,
            union.UnclosedSideCount,
            union.DuplicatesDropped);

        return new ContourRunResult(
            ContourMode.FloorUnion,
            rows,
            summary,
            false,
            floorCount,
            0,
            vertexCount,
            union.AreaSquareFeet * SquareFeetPerSquareMeter,
            union.UnclosedSideCount,
            union.DuplicatesDropped);
    }

    private static void AddGroups(List<ContourRow> rows, IReadOnlyList<ContourGroup> groups, ContourRowKind kind)
    {
        foreach (var group in groups)
        {
            var ownerText = ContourText.OwnerText(GetOwnerIds(group));
            var note = kind == ContourRowKind.InnerEdge
                ? ContourText.InnerEdgeNote
                : ContourText.WalkNote(group.WalkIndex);
            rows.Add(new ContourRow(
                rows.Count + 1,
                kind,
                SmartContourUnits.FeetToMillimeters(group.Length),
                ContourText.FormatPoint(group.Start),
                ContourText.FormatPoint(group.End),
                ownerText,
                note));
        }
    }

    private static IEnumerable<long> GetOwnerIds(ContourGroup group)
    {
        foreach (var side in group.Sides) yield return side.OwnerId;
    }
}
