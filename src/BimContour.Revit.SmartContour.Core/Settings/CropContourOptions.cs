namespace BimContour.Revit.SmartContour.Core.Settings;

/// <summary>
///     Options of the crop contour tool. The padding, merge and minimum-edge values are user-facing
///     millimetres; the computed feet properties feed the tracer.
/// </summary>
public sealed class CropContourOptions
{
    /// <summary>Outward offset around the collected content, mm.</summary>
    public double PaddingMillimeters { get; set; } = SmartContourDefaults.CropPaddingMillimeters;

    /// <summary>Faces closer than this are snapped together, mm.</summary>
    public double MergeToleranceMillimeters { get; set; } = SmartContourDefaults.CropMergeToleranceMillimeters;

    /// <summary>Shortest edge kept in the contour, mm.</summary>
    public double MinEdgeMillimeters { get; set; } = SmartContourDefaults.CropMinEdgeMillimeters;

    /// <summary>Include room footprints in addition to visible model elements.</summary>
    public bool IncludeRooms { get; set; } = true;

    /// <summary>Use only the selected elements; the selection must not be empty.</summary>
    public bool SelectedOnly { get; set; }

    /// <summary>Padding in feet.</summary>
    public double PaddingFeet => SmartContourUnits.MillimetersToFeet(Positive(PaddingMillimeters));

    /// <summary>Merge tolerance in feet.</summary>
    public double MergeToleranceFeet => SmartContourUnits.MillimetersToFeet(Positive(MergeToleranceMillimeters));

    /// <summary>Minimum edge length in feet.</summary>
    public double MinEdgeFeet => SmartContourUnits.MillimetersToFeet(Positive(MinEdgeMillimeters));

    private static double Positive(double value) => value > 0.0 ? value : 0.0;
}
