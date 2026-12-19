using System;

namespace BimContour.Revit.WallByFace.Core.Parameters;

/// <summary>
///     The perimeter of a created linear element: <c>p = 2·a + 2·b</c>, where <c>a</c> is the length the
///     engine already measured for the created element (the host wall length of a wall sweep, the wall
///     location length) and <c>b</c> is the width the user enters in the «Расчёт периметра» step. The step
///     fills «Demo_Периметр» of the created elements when the source element had no value to copy or
///     distribute.
/// </summary>
public static class PerimeterCalculator
{
    /// <summary>
    ///     Computes the perimeter of the created element. Both sides must be positive finite lengths; a
    ///     degenerate element (zero length) or an empty width field is not a perimeter and leaves the
    ///     parameter as it is.
    /// </summary>
    /// <param name="lengthMeters">The length of the created element, in metres.</param>
    /// <param name="widthMeters">The width from the step field, in metres.</param>
    /// <param name="perimeterMeters">When the method succeeds, the perimeter, in metres; zero otherwise.</param>
    /// <returns><see langword="true" /> when both sides are positive finite lengths.</returns>
    public static bool TryCompute(double lengthMeters, double widthMeters, out double perimeterMeters)
    {
        perimeterMeters = 0;
        if (!IsPositiveFinite(lengthMeters) || !IsPositiveFinite(widthMeters)) return false;

        perimeterMeters = 2.0 * (lengthMeters + widthMeters);
        return true;
    }

    /// <summary>Tells whether the value is a positive finite length.</summary>
    private static bool IsPositiveFinite(double value) =>
        !double.IsNaN(value) && !double.IsInfinity(value) && value > 0;
}
