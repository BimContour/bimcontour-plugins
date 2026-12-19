using System;

namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     A plain snapshot of one solid edge in metres, so the edge selection can be unit tested without
///     Revit: the length and the two endpoints. The Revit layer converts a corner read in feet
///     (<c>ElementEdge.ToCandidate</c>), the rule only sees this value.
/// </summary>
public readonly struct EdgeCandidate
{
    /// <summary>Creates the snapshot.</summary>
    /// <param name="lengthMeters">The edge length in metres.</param>
    /// <param name="startX">The X coordinate of the start point, in metres.</param>
    /// <param name="startY">The Y coordinate of the start point, in metres.</param>
    /// <param name="startZ">The Z coordinate of the start point, in metres.</param>
    /// <param name="endX">The X coordinate of the end point, in metres.</param>
    /// <param name="endY">The Y coordinate of the end point, in metres.</param>
    /// <param name="endZ">The Z coordinate of the end point, in metres.</param>
    public EdgeCandidate(
        double lengthMeters,
        double startX,
        double startY,
        double startZ,
        double endX,
        double endY,
        double endZ)
    {
        LengthMeters = lengthMeters;
        StartX = startX;
        StartY = startY;
        StartZ = startZ;
        EndX = endX;
        EndY = endY;
        EndZ = endZ;
    }

    /// <summary>The edge length in metres.</summary>
    public double LengthMeters { get; }

    /// <summary>The X coordinate of the start point, in metres.</summary>
    public double StartX { get; }

    /// <summary>The Y coordinate of the start point, in metres.</summary>
    public double StartY { get; }

    /// <summary>The Z coordinate of the start point, in metres.</summary>
    public double StartZ { get; }

    /// <summary>The X coordinate of the end point, in metres.</summary>
    public double EndX { get; }

    /// <summary>The Y coordinate of the end point, in metres.</summary>
    public double EndY { get; }

    /// <summary>The Z coordinate of the end point, in metres.</summary>
    public double EndZ { get; }

    /// <summary>The lower of the two endpoint elevations, in metres.</summary>
    public double MinZ => Math.Min(StartZ, EndZ);

    /// <summary>The higher of the two endpoint elevations, in metres.</summary>
    public double MaxZ => Math.Max(StartZ, EndZ);

    /// <summary>
    ///     The length of the horizontal projection of the edge: zero for a vertical edge, so the contour
    ///     rule can reject the vertical sides of a solid.
    /// </summary>
    public double HorizontalLength
    {
        get
        {
            var dx = EndX - StartX;
            var dy = EndY - StartY;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
