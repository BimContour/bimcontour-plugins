using System;

namespace BimContour.Revit.SmartContour.Core.Settings;

/// <summary>
///     Options of the floor union contour tool: what is drawn and the geometric tolerances. The
///     defaults are the production tolerances of the formwork pipeline.
/// </summary>
public sealed class UnionContourOptions
{
    /// <summary>Keep the openings of the floor polygons; off treats a floor as solid.</summary>
    public bool IncludeHoles { get; set; } = true;

    /// <summary>Draw the covered inner edges in addition to the perimeter and the openings.</summary>
    public bool ShowInnerEdges { get; set; }

    /// <summary>Create detail lines on the active view after the contour is built.</summary>
    public bool CreateLines { get; set; } = true;

    /// <summary>Delete the lines of the previous run (same line styles) before drawing.</summary>
    public bool RemovePreviousLines { get; set; } = true;

    /// <summary>Arrangement tolerance, mm.</summary>
    public double ArrangementToleranceMillimeters { get; set; } = SmartContourDefaults.UnionArrangementToleranceMillimeters;

    /// <summary>Coverage probe offset, mm.</summary>
    public double ProbeOffsetMillimeters { get; set; } = SmartContourDefaults.UnionProbeOffsetMillimeters;

    /// <summary>Coincident sub-edge deduplication tolerance, mm.</summary>
    public double DeduplicationToleranceMillimeters { get; set; } = SmartContourDefaults.UnionDeduplicationToleranceMillimeters;

    /// <summary>Vertex snap tolerance, mm.</summary>
    public double SnapToleranceMillimeters { get; set; } = SmartContourDefaults.UnionSnapToleranceMillimeters;

    /// <summary>Collinear merge angle tolerance, degrees.</summary>
    public double CollinearAngleToleranceDegrees { get; set; } = SmartContourDefaults.UnionCollinearAngleToleranceDegrees;

    /// <summary>Collinear merge lateral tolerance, mm.</summary>
    public double CollinearLateralToleranceMillimeters { get; set; } = SmartContourDefaults.UnionCollinearLateralToleranceMillimeters;

    /// <summary>Inner chain gap tolerance, mm.</summary>
    public double CollinearGapToleranceMillimeters { get; set; } = SmartContourDefaults.UnionCollinearGapToleranceMillimeters;

    /// <summary>Arrangement tolerance in feet.</summary>
    public double ArrangementToleranceFeet => SmartContourUnits.MillimetersToFeet(Positive(ArrangementToleranceMillimeters));

    /// <summary>Coverage probe offset in feet; never zero, so both probes stay on opposite sides of an edge.</summary>
    public double ProbeOffsetFeet => SmartContourUnits.MillimetersToFeet(Math.Max(ProbeOffsetMillimeters, 0.01));

    /// <summary>Deduplication tolerance in feet.</summary>
    public double DeduplicationToleranceFeet => SmartContourUnits.MillimetersToFeet(Positive(DeduplicationToleranceMillimeters));

    /// <summary>Snap tolerance in feet.</summary>
    public double SnapToleranceFeet => SmartContourUnits.MillimetersToFeet(Positive(SnapToleranceMillimeters));

    /// <summary>Lateral tolerance in feet.</summary>
    public double CollinearLateralToleranceFeet => SmartContourUnits.MillimetersToFeet(Positive(CollinearLateralToleranceMillimeters));

    /// <summary>Inner chain gap tolerance in feet.</summary>
    public double CollinearGapToleranceFeet => SmartContourUnits.MillimetersToFeet(Positive(CollinearGapToleranceMillimeters));

    private static double Positive(double value) => value > 0.0 ? value : 0.0;
}
