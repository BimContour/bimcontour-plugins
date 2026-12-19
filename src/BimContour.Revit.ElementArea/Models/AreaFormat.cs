using System.Globalization;

namespace BimContour.Revit.ElementArea.Models;

/// <summary>
///     The rounding and formatting rules of the computed area: the value is kept at three decimals
///     (0.001 m²) and shown as a number in the current culture, so the table and the clipboard read
///     the same.
/// </summary>
public static class AreaFormat
{
    /// <summary>The number of decimal places the computed area is rounded to (0.001 m²).</summary>
    public const int Decimals = 3;

    /// <summary>
    ///     The write tolerance in square meters: a difference of up to 0.0005 m² counts as the same
    ///     value, so a parameter already holding the computed area is not rewritten on every run.
    /// </summary>
    public const double WriteToleranceSquareMeters = 0.0005;

    /// <summary>
    ///     Rounds the area to <see cref="Decimals" /> decimal places, away from zero — a value
    ///     halfway between two thousandths rounds up, as users expect from a construction area.
    /// </summary>
    /// <param name="areaSquareMeters">The area in square meters.</param>
    public static double Round(double areaSquareMeters)
    {
        if (double.IsNaN(areaSquareMeters) || double.IsInfinity(areaSquareMeters)) return 0.0;

        return Math.Round(areaSquareMeters, Decimals, MidpointRounding.AwayFromZero);
    }

    /// <summary>Formats the area for the table, the plaque and the clipboard with three decimals.</summary>
    /// <param name="areaSquareMeters">The area in square meters.</param>
    public static string Value(double areaSquareMeters)
        => Round(areaSquareMeters).ToString("0.000", CultureInfo.CurrentCulture);

    /// <summary>
    ///     Whether the parameter must be written: it has no value yet, or its current value differs
    ///     from the computed one by more than <paramref name="tolerance" />.
    /// </summary>
    /// <param name="oldValueSquareMeters">The current parameter value in square meters, or <see langword="null" /> when it is empty.</param>
    /// <param name="newValueSquareMeters">The computed area in square meters.</param>
    /// <param name="tolerance">The tolerated difference in square meters.</param>
    public static bool NeedsWrite(
        double? oldValueSquareMeters,
        double newValueSquareMeters,
        double tolerance = WriteToleranceSquareMeters)
    {
        if (double.IsNaN(newValueSquareMeters) || double.IsInfinity(newValueSquareMeters)) return false;
        if (oldValueSquareMeters is null) return true;

        var oldValue = oldValueSquareMeters.Value;
        if (double.IsNaN(oldValue) || double.IsInfinity(oldValue)) return true;

        return Math.Abs(oldValue - newValueSquareMeters) > tolerance;
    }
}
