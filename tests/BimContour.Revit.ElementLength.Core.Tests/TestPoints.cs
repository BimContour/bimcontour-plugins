using BimContour.Revit.ElementLength.Core.Geometry;

namespace BimContour.Revit.ElementLength.Core.Tests;

/// <summary>
///     Shared builders of the point clouds the geometry tests run on: box corners and the
///     two-square beams that stand for a tessellated structural member.
/// </summary>
internal static class TestPoints
{
    /// <summary>The 8 corners of an axis-aligned box from (x1,y1,z1) to (x2,y2,z2).</summary>
    public static Point3[] Box(double x1, double y1, double z1, double x2, double y2, double z2)
    {
        return
        [
            new(x1, y1, z1), new(x2, y1, z1), new(x2, y2, z1), new(x1, y2, z1),
            new(x1, y1, z2), new(x2, y1, z2), new(x2, y2, z2), new(x1, y2, z2)
        ];
    }

    /// <summary>A beam along X: two ±100 squares at x=0 and x=length.</summary>
    public static Point3[] BeamAlongX(double lengthMm)
    {
        return
        [
            new(0, -100, -100), new(0, 100, -100), new(0, 100, 100), new(0, -100, 100),
            new(lengthMm, -100, -100), new(lengthMm, 100, -100), new(lengthMm, 100, 100), new(lengthMm, -100, 100)
        ];
    }

    /// <summary>
    ///     The inclined tie from the reference model: two ±100 squares perpendicular to the 45°
    ///     direction (4720, 4720, 0), a 6675 mm axis through a 4720×4720×200 bounding box.
    /// </summary>
    public static Point3[] InclinedTie45()
    {
        // The section offsets run along v = (−1, 1, 0)/√2 and z, so every corner of a square
        // projects onto the axis at its center — the span is exactly the centerline length.
        var v = 100.0 / Math.Sqrt(2.0);
        return
        [
            new(-v, v, -100), new(-v, v, 100), new(v, -v, 100), new(v, -v, -100),
            new(4720 - v, 4720 + v, -100), new(4720 - v, 4720 + v, 100),
            new(4720 + v, 4720 - v, 100), new(4720 + v, 4720 - v, -100)
        ];
    }
}
