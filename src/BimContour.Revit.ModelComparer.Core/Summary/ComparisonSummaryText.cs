using System.Globalization;
using System.Text;
using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Summary;

/// <summary>
///     Formats the one-line run summary shown in the window: the element counters of both model
///     versions and the number of reported differences. Kept in the domain layer so the exact
///     wording is covered by unit tests.
/// </summary>
public static class ComparisonSummaryText
{
    /// <summary>
    ///     Formats the counters as
    ///     «В старой модели: 1200 · в новой: 1210 · сопоставлено: 1150 · только в старой: 50 · только в новой: 60 ·
    ///     код изменился: 7 · код появился: 2 · код пропал: 1 · геометрия изменилась: 4». Numbers carry no
    ///     group separators, so the line does not depend on the current culture.
    /// </summary>
    /// <param name="summary">The counters of one comparison run.</param>
    public static string Format(ComparisonSummary summary)
    {
        if (summary is null) throw new System.ArgumentNullException(nameof(summary));

        var builder = new StringBuilder(190);
        builder.Append("В старой модели: ").Append(FormatNumber(summary.OriginalElementCount));
        builder.Append(" · в новой: ").Append(FormatNumber(summary.ModifiedElementCount));
        builder.Append(" · сопоставлено: ").Append(FormatNumber(summary.MatchedCount));
        builder.Append(" · только в старой: ").Append(FormatNumber(summary.OnlyInOriginalCount));
        builder.Append(" · только в новой: ").Append(FormatNumber(summary.OnlyInModifiedCount));
        builder.Append(" · код изменился: ").Append(FormatNumber(summary.CodeChangedCount));
        builder.Append(" · код появился: ").Append(FormatNumber(summary.CodeAddedCount));
        builder.Append(" · код пропал: ").Append(FormatNumber(summary.CodeLostCount));
        builder.Append(" · геометрия изменилась: ").Append(FormatNumber(summary.GeometryChangedCount));
        return builder.ToString();
    }

    private static string FormatNumber(int value) => value.ToString(CultureInfo.InvariantCulture);
}
