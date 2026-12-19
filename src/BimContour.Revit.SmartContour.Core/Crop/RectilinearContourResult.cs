using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Crop;

/// <summary>
///     The result of the rectilinear crop trace: the closed polygon points plus the flag that says
///     the coverage grid was too large and the tracer fell back to the bounding rectangle.
/// </summary>
public sealed class RectilinearContourResult
{
    /// <summary>Creates a result.</summary>
    public RectilinearContourResult(IReadOnlyList<PlanPoint> points, bool usedBoundingRectangleFallback)
    {
        Points = points ?? throw new ArgumentNullException(nameof(points));
        UsedBoundingRectangleFallback = usedBoundingRectangleFallback;
    }

    /// <summary>An empty result: no contour could be built.</summary>
    public static RectilinearContourResult Empty { get; } =
        new(Array.Empty<PlanPoint>(), false);

    /// <summary>The contour vertices in input coordinates.</summary>
    public IReadOnlyList<PlanPoint> Points { get; }

    /// <summary>True when the grid guard replaced the tight contour with the bounding rectangle.</summary>
    public bool UsedBoundingRectangleFallback { get; }

    /// <summary>True when fewer than three points were produced.</summary>
    public bool IsEmpty => Points.Count < 3;

    /// <summary>The absolute polygon area, square feet.</summary>
    public double Area => IsEmpty ? 0.0 : Math.Abs(PlanarGeometry.SignedArea(Points));

    /// <summary>The bounding box of the contour.</summary>
    public PlanBox Bounds => PlanBox.FromPoints(Points);
}
