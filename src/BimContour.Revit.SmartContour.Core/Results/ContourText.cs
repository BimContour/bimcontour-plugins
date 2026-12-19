using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Results;

/// <summary>
///     User-facing Russian texts of the contour results: labels, coordinates, lengths, areas and the
///     one-line summaries. Kept in the domain so the wording is unit tested once.
/// </summary>
public static class ContourText
{
    private const double SquareFeetPerSquareMeter = 0.09290304;

    /// <summary>The Russian label of a row kind.</summary>
    public static string KindLabel(ContourRowKind kind) => kind switch
    {
        ContourRowKind.Perimeter => "Периметр",
        ContourRowKind.Hole => "Проём",
        ContourRowKind.InnerEdge => "Внутреннее ребро",
        _ => "Неизвестно"
    };

    /// <summary>The Russian label of the tool.</summary>
    public static string ModeLabel(ContourMode mode) => mode switch
    {
        ContourMode.ViewCrop => "Обрезка вида",
        ContourMode.FloorUnion => "Контур перекрытий",
        _ => "Неизвестно"
    };

    /// <summary>Formats a length in millimetres without a trailing zero fraction.</summary>
    public static string FormatLength(double millimeters) =>
        millimeters.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Formats a plan point as «X; Y», millimetres.</summary>
    public static string FormatPoint(PlanPoint point) => FormattableString.Invariant(
        $"{SmartContourUnits.FeetToMillimetersRounded(point.X):0.#}; {SmartContourUnits.FeetToMillimetersRounded(point.Y):0.#}");

    /// <summary>Formats an area given in square feet as square metres.</summary>
    public static string FormatArea(double squareFeet) =>
        Math.Max(0.0, squareFeet * SquareFeetPerSquareMeter).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Formats the distinct owner ids; an empty list is a dash.</summary>
    public static string OwnerText(IEnumerable<long> ownerIds)
    {
        if (ownerIds is null) return "—";

        var ids = ownerIds.Distinct().OrderBy(id => id).ToList();
        if (ids.Count == 0) return "—";

        const int maximumShown = 8;
        var shown = string.Join(", ", ids.Take(maximumShown));
        return ids.Count <= maximumShown ? shown : shown + ", …";
    }

    /// <summary>The note of a walk line.</summary>
    public static string WalkNote(int walkIndex) => $"Обход {walkIndex + 1}";

    /// <summary>The note of an inner edge chain.</summary>
    public static string InnerEdgeNote => "Внутреннее ребро";

    /// <summary>
    ///     The one-line summary of the crop run. The fallback sentence is appended only when the
    ///     coverage grid was too large and the contour was replaced with the bounding rectangle.
    /// </summary>
    public static string CropSummary(
        int elementCount,
        int roomCount,
        int vertexCount,
        double areaSquareFeet,
        bool usedBoundingRectangleFallback)
    {
        var builder = new StringBuilder();
        builder.Append("Обрезка вида: элементов ").Append(elementCount);
        builder.Append(", помещений ").Append(roomCount);
        builder.Append(", вершин ").Append(vertexCount);
        builder.Append(", площадь ").Append(FormatArea(areaSquareFeet)).Append(" м².");
        if (usedBoundingRectangleFallback)
            builder.Append(" Контур заменён габаритным прямоугольником: слишком много уникальных координат.");

        return builder.ToString();
    }

    /// <summary>The one-line summary of the floor union run.</summary>
    public static string UnionSummary(
        int floorCount,
        int walkCount,
        int perimeterGroupCount,
        int holeGroupCount,
        int innerGroupCount,
        double areaSquareFeet,
        int unclosedSideCount,
        int duplicatesDropped)
    {
        var builder = new StringBuilder();
        builder.Append("Контур перекрытий: перекрытий ").Append(floorCount);
        builder.Append(", обходов ").Append(walkCount);
        builder.Append(", линий периметра ").Append(perimeterGroupCount);
        builder.Append(", проёмов ").Append(holeGroupCount);
        builder.Append(", внутренних рёбер ").Append(innerGroupCount);
        builder.Append(", площадь ").Append(FormatArea(areaSquareFeet)).Append(" м².");
        if (unclosedSideCount > 0) builder.Append(" Вне обхода сторон: ").Append(unclosedSideCount).Append('.');
        if (duplicatesDropped > 0) builder.Append(" Дублей отброшено: ").Append(duplicatesDropped).Append('.');
        return builder.ToString();
    }
}
