using System;

namespace BimContour.Revit.CurtainWallRounding.Core.Rounding;

/// <summary>
///     Pure length arithmetic of the module. Revit internal units are feet; the caller converts a
///     curve length to millimetres before calling these methods.
/// </summary>
public static class LengthRounding
{
    /// <summary>The length multiple the module rounds to, in millimetres.</summary>
    public const double StepMillimeters = 5d;

    /// <summary>
    ///     A length this close to a multiple is treated as already being that multiple. The tolerance
    ///     absorbs the floating-point noise of the feet-to-millimetres conversion.
    /// </summary>
    public const double ToleranceMillimeters = 0.001d;

    /// <summary>Rounds a length in millimetres to the nearest multiple of five (or up/down).</summary>
    /// <param name="lengthMillimeters">The source length, in millimetres; must be finite and non-negative.</param>
    /// <param name="direction">Whether the nearest, the upper or the lower multiple is wanted.</param>
    /// <returns>The target length in millimetres; an already exact multiple is returned unchanged.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The length is not a finite non-negative number, or the direction is not a defined value.
    /// </exception>
    public static double Round(double lengthMillimeters, RoundingDirection direction)
    {
        if (double.IsNaN(lengthMillimeters) || double.IsInfinity(lengthMillimeters))
            throw new ArgumentOutOfRangeException(nameof(lengthMillimeters), lengthMillimeters, "Длина должна быть конечным числом.");
        if (lengthMillimeters < 0)
            throw new ArgumentOutOfRangeException(nameof(lengthMillimeters), lengthMillimeters, "Длина не может быть отрицательной.");
        if (direction is not (RoundingDirection.Nearest or RoundingDirection.Up or RoundingDirection.Down))
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "Неизвестное направление округления.");

        var nearest = Math.Round(lengthMillimeters / StepMillimeters, MidpointRounding.AwayFromZero) * StepMillimeters;
        if (Math.Abs(lengthMillimeters - nearest) <= ToleranceMillimeters) return nearest;

        return direction switch
        {
            RoundingDirection.Up => Math.Ceiling((lengthMillimeters - ToleranceMillimeters) / StepMillimeters) * StepMillimeters,
            RoundingDirection.Down => Math.Floor((lengthMillimeters + ToleranceMillimeters) / StepMillimeters) * StepMillimeters,
            _ => nearest
        };
    }
}
