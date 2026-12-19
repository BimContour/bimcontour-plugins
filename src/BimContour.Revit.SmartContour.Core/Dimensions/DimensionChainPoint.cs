using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Dimensions;

/// <summary>
///     One tick of a planned dimension chain: the projected point on the chain line, the original
///     contour point used for the spatial reference lookup, and the source indices.
/// </summary>
public sealed class DimensionChainPoint
{
    /// <summary>Creates a tick.</summary>
    public DimensionChainPoint(PlanPoint point, PlanPoint geometryPoint, int junctionIndex, int axisIndex)
    {
        Point = point;
        GeometryPoint = geometryPoint;
        JunctionIndex = junctionIndex;
        AxisIndex = axisIndex;
    }

    /// <summary>The point on the offset chain line, feet.</summary>
    public PlanPoint Point { get; }

    /// <summary>The original contour point before projection; the reference lookup uses it.</summary>
    public PlanPoint GeometryPoint { get; }

    /// <summary>The index of the side whose end this tick is; -1 for the first tick or an axis.</summary>
    public int JunctionIndex { get; }

    /// <summary>The index of the anchor axis; -1 for a contour point.</summary>
    public int AxisIndex { get; }
}
