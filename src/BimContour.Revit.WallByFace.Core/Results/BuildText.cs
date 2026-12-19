using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BimContour.Revit.WallByFace.Core.Targets;

namespace BimContour.Revit.WallByFace.Core.Results;

/// <summary>
///     User-facing texts of the results table: the status label of a row and the one-line summary under
///     the table. Kept in the domain so the wording is unit tested once instead of being scattered over
///     the view models.
/// </summary>
public static class BuildText
{
    /// <summary>The Russian label of a run status.</summary>
    public static string StatusLabel(BuildStatus status) => status switch
    {
        BuildStatus.Found => "Найден",
        BuildStatus.Built => "Построено",
        BuildStatus.Skipped => "Пропущен",
        BuildStatus.Error => "Ошибка",
        _ => "Неизвестно"
    };

    /// <summary>
    ///     The one-line summary of a run: how many elements were found, how many elements of the target
    ///     category were built, how many source elements were skipped and how many failed. The walls
    ///     report the total face area of the face modes and the total belt length of the edge-wall basis;
    ///     the profiles report the total edge length: «Элементов: N; профилей: K; длина: L м; пропущено: S;
    ///     ошибок: E».
    /// </summary>
    /// <param name="rows">The result rows of the run, in the filter order.</param>
    /// <param name="target">The target category of the run.</param>
    public static string Summary(IReadOnlyList<BuildRow> rows, TargetKind target)
    {
        if (rows is null) throw new ArgumentNullException(nameof(rows));

        var createdCount = 0;
        var area = 0.0;
        var length = 0.0;
        var skipped = 0;
        var errors = 0;
        foreach (var row in rows)
        {
            createdCount += row.CreatedCount;
            area += row.AreaSquareMeters;
            length += row.LengthMeters;
            if (row.Status == BuildStatus.Skipped) skipped++;
            if (row.Status == BuildStatus.Error) errors++;
        }

        var builder = new StringBuilder();
        builder.Append("Элементов: ").Append(rows.Count.ToString(CultureInfo.InvariantCulture));
        if (!TargetText.CreatesWalls(target))
        {
            builder.Append("; профилей: ").Append(createdCount.ToString(CultureInfo.InvariantCulture));
            builder.Append("; длина: ")
                .Append(length.ToString("0.###", CultureInfo.InvariantCulture))
                .Append(" м");
        }
        else
        {
            builder.Append("; стен: ").Append(createdCount.ToString(CultureInfo.InvariantCulture));
        }

        builder.Append("; пропущено: ").Append(skipped.ToString(CultureInfo.InvariantCulture));
        builder.Append("; ошибок: ").Append(errors.ToString(CultureInfo.InvariantCulture));
        if (!TargetText.CreatesWalls(target) || createdCount == 0) return builder.ToString();

        if (area > 0)
        {
            builder.Append("; площадь: ")
                .Append(area.ToString("0.###", CultureInfo.InvariantCulture))
                .Append(" м²");
        }

        // The wall edge basis creates walls along the element edges: it measures the belt length instead
        // of the face area of the face-by-face modes.
        if (length > 0)
        {
            builder.Append("; длина: ")
                .Append(length.ToString("0.###", CultureInfo.InvariantCulture))
                .Append(" м");
        }

        return builder.ToString();
    }
}
