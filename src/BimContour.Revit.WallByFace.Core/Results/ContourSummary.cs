using System.Globalization;

namespace BimContour.Revit.WallByFace.Core.Results;

/// <summary>The one-line summary of a run for the status bar and the results tab.</summary>
public static class ContourSummary
{
    /// <summary>Builds the summary line.</summary>
    /// <param name="found">The number of the source walls that became a part of a closed contour.</param>
    /// <param name="loops">The number of closed contours found.</param>
    /// <param name="built">The number of the created walls.</param>
    /// <param name="skipped">The number of the skipped walls.</param>
    /// <param name="errors">The number of the walls with an error.</param>
    public static string Describe(int found, int loops, int built, int skipped, int errors) =>
        string.Format(
            CultureInfo.CurrentCulture,
            "Найдено стен: {0}; контуров: {1}; построено: {2}; пропущено: {3}; ошибок: {4}",
            found,
            loops,
            built,
            skipped,
            errors);
}
