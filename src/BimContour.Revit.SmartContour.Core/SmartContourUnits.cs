using System;

namespace BimContour.Revit.SmartContour.Core;

/// <summary>
///     Converts between the user-facing millimetres and the Revit internal unit, the foot.
/// </summary>
public static class SmartContourUnits
{
    /// <summary>Millimetres in one foot; the Revit API works in feet.</summary>
    public const double MillimetersPerFoot = 304.8;

    /// <summary>Converts millimetres to feet.</summary>
    public static double MillimetersToFeet(double millimeters) => millimeters / MillimetersPerFoot;

    /// <summary>Converts feet to millimetres.</summary>
    public static double FeetToMillimeters(double feet) => feet * MillimetersPerFoot;

    /// <summary>Converts feet to millimetres and rounds to one decimal place.</summary>
    public static double FeetToMillimetersRounded(double feet) => Math.Round(FeetToMillimeters(feet), 1, MidpointRounding.AwayFromZero);
}
