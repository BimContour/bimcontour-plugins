using System.Globalization;
using BimContour.Revit.LinkedElementFinder.Core.Results;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     The one-line summary of a search run shared by the «Поиск» and «Результаты» status bars.
/// </summary>
internal static class SearchSummaryText
{
    /// <summary>
    ///     Formats the counters as «Найдено X, не найдено Y, ошибок Z, незагруженных связей N.».
    /// </summary>
    public static string Format(SearchSummary summary) => string.Format(
        CultureInfo.InvariantCulture,
        "Найдено {0}, не найдено {1}, ошибок {2}, незагруженных связей {3}.",
        summary.Found,
        summary.NotFound,
        summary.Errors,
        summary.UnloadedSources);
}
