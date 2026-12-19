using System;

namespace BimContour.Revit.SmartContour.Core.Dimensions;

/// <summary>
///     Options of the dimension chain planner. Lengths are user-facing millimetres; the computed
///     feet values feed the pure planner.
/// </summary>
public sealed class DimensionChainOptions
{
    /// <summary>Distance of the dimension line from the outermost contour point, mm.</summary>
    public double ChainOffsetMillimeters { get; set; } = 1000.0;

    /// <summary>Break a chain when its projection exceeds this length; off means one chain per facade.</summary>
    public bool OneChainPerFacade { get; set; } = true;

    /// <summary>Maximum chain length when <see cref="OneChainPerFacade" /> is off, mm.</summary>
    public double ChainMaxLengthMillimeters { get; set; } = 10_000.0;

    /// <summary>Maximum length of a short jog leg absorbed by a chain, mm; zero disables absorption.</summary>
    public double JogMaxLengthMillimeters { get; set; } = 1500.0;

    /// <summary>Maximum deviation from the chain direction that still continues the chain, degrees.</summary>
    public double DirectionToleranceDegrees { get; set; } = 0.5;

    /// <summary>Tolerance of a zero-length segment and of an axis on a vertex, mm.</summary>
    public double ZeroSegmentToleranceMillimeters { get; set; } = 1.0;

    /// <summary>Tolerance of a reference face perpendicularity to the chain direction, degrees.</summary>
    public double PerpendicularToleranceDegrees { get; set; } = 2.0;

    /// <summary>Use grid axes as chain anchors.</summary>
    public bool UseAxisAnchors { get; set; } = true;

    /// <summary>The chain offset in feet.</summary>
    public double ChainOffsetFeet => SmartContourUnits.MillimetersToFeet(Positive(ChainOffsetMillimeters));

    /// <summary>The chain length limit in feet; infinity for one chain per facade.</summary>
    public double ChainMaxLengthFeet => OneChainPerFacade
        ? double.PositiveInfinity
        : SmartContourUnits.MillimetersToFeet(Positive(ChainMaxLengthMillimeters));

    /// <summary>The jog leg limit in feet.</summary>
    public double JogMaxLengthFeet => SmartContourUnits.MillimetersToFeet(Positive(JogMaxLengthMillimeters));

    /// <summary>The zero-segment tolerance in feet.</summary>
    public double ZeroSegmentToleranceFeet => SmartContourUnits.MillimetersToFeet(Positive(ZeroSegmentToleranceMillimeters));

    private static double Positive(double value) => value > 0.0 ? value : 0.0;
}
