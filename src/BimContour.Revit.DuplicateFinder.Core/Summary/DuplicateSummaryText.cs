using System;
using System.Collections.Generic;
using System.Globalization;
using BimContour.Revit.DuplicateFinder.Core.Detection;

namespace BimContour.Revit.DuplicateFinder.Core.Summary;

/// <summary>
///     Formats the one-line run summary shown in the window's status bar. Kept in the domain layer so
///     the wording/«что показывать при нуле» rules are covered by unit tests.
/// </summary>
public static class DuplicateSummaryText
{
    /// <summary>
    ///     Formats the counters as
    ///     «Проверено элементов: 620 · пропущено без геометрии: 3 · групп дублей: 2 (из них вложенных: 1) ·
    ///     лишних элементов: 3». The «пропущено без геометрии» part appears only when there are skipped
    ///     elements, the «из них вложенных» part — only when a nested-code group was found; when no
    ///     duplicates were found the last counters become «дублей не найдено».
    /// </summary>
    public static string Format(DuplicateReport report)
    {
        if (report is null) throw new ArgumentNullException(nameof(report));

        var parts = new List<string>(4)
        {
            string.Format(CultureInfo.InvariantCulture, "Проверено элементов: {0}", report.ElementCount)
        };

        if (report.ElementsWithoutGeometry > 0)
            parts.Add(string.Format(
                CultureInfo.InvariantCulture,
                "пропущено без геометрии: {0}",
                report.ElementsWithoutGeometry));

        if (report.ClusterCount > 0)
        {
            parts.Add(report.NestedClusterCount > 0
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "групп дублей: {0} (из них вложенных: {1})",
                    report.ClusterCount,
                    report.NestedClusterCount)
                : string.Format(CultureInfo.InvariantCulture, "групп дублей: {0}", report.ClusterCount));

            parts.Add(string.Format(CultureInfo.InvariantCulture, "лишних элементов: {0}", report.DuplicateCount));
        }
        else
        {
            parts.Add("дублей не найдено");
        }

        return string.Join(" · ", parts);
    }
}
