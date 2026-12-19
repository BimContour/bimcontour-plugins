namespace BimContour.Revit.SmartContour.Core;

/// <summary>
///     Default tolerances of the contour algorithms, in millimetres and degrees. The values are the
///     production defaults of the formwork contour pipeline: wide enough to absorb modelling noise
///     (100 mm gaps, 10 mm vertex snap) and narrow enough to keep the contour tight.
/// </summary>
public static class SmartContourDefaults
{
    /// <summary>Outward offset of the crop contour around the content, mm.</summary>
    public const double CropPaddingMillimeters = 300.0;

    /// <summary>Faces closer than this are snapped together, mm; closes small gaps and straightens steps.</summary>
    public const double CropMergeToleranceMillimeters = 100.0;

    /// <summary>Shortest edge kept in the crop contour, mm; shorter steps collapse outward.</summary>
    public const double CropMinEdgeMillimeters = 300.0;

    /// <summary>XY margin around the view crop box when elements are collected, mm.</summary>
    public const double CropAreaMarginMillimeters = 1000.0;

    /// <summary>Bottom of the horizontal cut band below the cut plane, mm.</summary>
    public const double CropCutBandBelowMillimeters = 1400.0;

    /// <summary>Top of the horizontal cut band above the cut plane, mm.</summary>
    public const double CropCutBandAboveMillimeters = 1000.0;

    /// <summary>Tolerance of the edge arrangement (splitting at intersections), mm.</summary>
    public const double UnionArrangementToleranceMillimeters = 10.0;

    /// <summary>Offset of the coverage probes from an edge midpoint, mm.</summary>
    public const double UnionProbeOffsetMillimeters = 1.0;

    /// <summary>Tolerance of coincident sub-edge deduplication, mm.</summary>
    public const double UnionDeduplicationToleranceMillimeters = 1.0;

    /// <summary>Tolerance of vertex snapping when sides are stitched into a walk, mm.</summary>
    public const double UnionSnapToleranceMillimeters = 10.0;

    /// <summary>Maximum angle between two sides merged into one line, degrees.</summary>
    public const double UnionCollinearAngleToleranceDegrees = 0.5;

    /// <summary>Maximum lateral offset of a side end from the merged line, mm.</summary>
    public const double UnionCollinearLateralToleranceMillimeters = 1.0;

    /// <summary>Maximum gap between two inner edges merged into one chain, mm.</summary>
    public const double UnionCollinearGapToleranceMillimeters = 1.0;

    /// <summary>
    ///     Largest coverage grid the rectilinear tracer accepts. More cells are faster to replace with
    ///     the bounding rectangle than to allocate a multi-gigabyte array.
    /// </summary>
    public const int MaxGridCells = 500_000;
}
