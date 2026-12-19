using System.Collections.Generic;

namespace BimContour.Revit.LinkedElementFinder.Core.Results;

/// <summary>
///     Counters of one search run, shown in the window's status line.
/// </summary>
public sealed class SearchSummary
{
    /// <summary>The number of requested ids.</summary>
    public int Requested { get; set; }

    /// <summary>The number of rows where the element was found (with or without geometry).</summary>
    public int Found { get; set; }

    /// <summary>The number of requested ids no selected source contains.</summary>
    public int NotFound { get; set; }

    /// <summary>The number of lookups that failed.</summary>
    public int Errors { get; set; }

    /// <summary>The number of selected sources that are not loaded, so they were not searched.</summary>
    public int UnloadedSources { get; set; }

    /// <summary>The total number of result rows (found rows plus one not-found row per missing id).</summary>
    public int Rows => Found + NotFound + Errors;
}

/// <summary>
///     Builds a <see cref="SearchSummary" /> from result rows.
/// </summary>
public static class SearchSummaryCalculator
{
    /// <summary>
    ///     Counts the rows by status. <paramref name="requested" /> is the number of distinct ids the
    ///     user searched for; <paramref name="unloadedSources" /> is the number of selected links that
    ///     were not loaded and therefore skipped.
    /// </summary>
    public static SearchSummary Calculate(IEnumerable<LinkedSearchRow> rows, int requested, int unloadedSources)
    {
        var summary = new SearchSummary { Requested = requested, UnloadedSources = unloadedSources };

        foreach (var row in rows)
        {
            switch (row.Status)
            {
                case LinkedElementStatus.Found:
                case LinkedElementStatus.FoundWithoutGeometry:
                    summary.Found++;
                    break;
                case LinkedElementStatus.NotFound:
                    summary.NotFound++;
                    break;
                default:
                    summary.Errors++;
                    break;
            }
        }

        return summary;
    }
}
