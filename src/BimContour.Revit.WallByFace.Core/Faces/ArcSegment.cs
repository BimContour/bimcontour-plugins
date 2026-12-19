using System;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     Represents one arc of the bottom edge of a face group, reduced to the three angles a covering
///     arc needs: the angles of its start point, its middle point and its end point in the horizontal
///     plane. The middle point is the point halfway along the sweep (the arc evaluated at the
///     normalised parameter 0.5), not just any point inside the arc: the direction of the sweep is
///     derived from it. The angles are measured in radians in the horizontal plane from world +X towards
///     world +Y (counter-clockwise seen from above); the arc always runs from the start angle to the end
///     angle through the middle angle, and its sweep is strictly less than 2π.
/// </summary>
public readonly struct ArcSegment
{
    /// <summary>Creates the segment.</summary>
    /// <param name="startAngleRadians">The angle of the start point of the arc, in radians.</param>
    /// <param name="middleAngleRadians">The angle of the sweep midpoint of the arc, in radians: the point at the normalised parameter 0.5.</param>
    /// <param name="endAngleRadians">The angle of the end point of the arc, in radians.</param>
    public ArcSegment(double startAngleRadians, double middleAngleRadians, double endAngleRadians)
    {
        StartAngleRadians = startAngleRadians;
        MiddleAngleRadians = middleAngleRadians;
        EndAngleRadians = endAngleRadians;
    }

    /// <summary>Gets the angle of the start point of the arc, in radians in the horizontal plane.</summary>
    public double StartAngleRadians { get; }

    /// <summary>Gets the angle of the sweep midpoint of the arc, in radians in the horizontal plane.</summary>
    public double MiddleAngleRadians { get; }

    /// <summary>Gets the angle of the end point of the arc, in radians in the horizontal plane.</summary>
    public double EndAngleRadians { get; }
}
