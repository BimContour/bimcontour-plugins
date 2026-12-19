namespace BimContour.Revit.DuplicateFinder.Core.Units;

/// <summary>
///     Converts between the user-facing millimetres and Revit's internal unit (feet). The detector
///     compares in feet and reports deviations in millimetres, so the conversion lives in one place.
/// </summary>
public static class UnitConverter
{
    /// <summary>One millimetre expressed in feet (a foot is exactly 304.8 millimetres).</summary>
    public const double FeetPerMillimeter = 1.0 / 304.8;

    /// <summary>Converts a millimetre value to feet.</summary>
    public static double MillimetersToFeet(double millimeters) => millimeters * FeetPerMillimeter;

    /// <summary>Converts a feet value to millimetres.</summary>
    public static double FeetToMillimeters(double feet) => feet / FeetPerMillimeter;
}
