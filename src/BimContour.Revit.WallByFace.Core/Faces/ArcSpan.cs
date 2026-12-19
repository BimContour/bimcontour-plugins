using System;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     Represents the single arc that covers the bottom edges of a group of curved faces, in the
///     coordinate system of <c>Arc.Create(center, radius, startAngle, endAngle, xAxis, yAxis)</c>: the
///     x axis is world +X, and the y axis is world +Y when <see cref="CounterClockwise" /> is
///     <see langword="true" /> and world −Y when it is <see langword="false" />. The arc always runs
///     from <see cref="StartAngleRadians" /> to <see cref="EndAngleRadians" /> with a positive sweep;
///     the start angle is in [0, 2π), and the end angle is the start angle plus the sweep — greater
///     than the start angle and allowed to exceed 2π.
/// </summary>
public readonly struct ArcSpan
{
    /// <summary>Creates the covering arc.</summary>
    /// <param name="startAngleRadians">The start angle of the arc, in radians, in [0, 2π).</param>
    /// <param name="endAngleRadians">The end angle of the arc, in radians: the start angle plus the sweep, greater than the start angle.</param>
    /// <param name="counterClockwise">
    ///     <see langword="true" /> for an arc running counter-clockwise in the world;
    ///     <see langword="false" /> for a clockwise arc, whose coordinate system has the y axis
    ///     mirrored to world −Y.
    /// </param>
    public ArcSpan(double startAngleRadians, double endAngleRadians, bool counterClockwise)
    {
        StartAngleRadians = startAngleRadians;
        EndAngleRadians = endAngleRadians;
        CounterClockwise = counterClockwise;
    }

    /// <summary>Gets the start angle of the arc, in radians, in [0, 2π).</summary>
    public double StartAngleRadians { get; }

    /// <summary>Gets the end angle of the arc, in radians: the start angle plus the sweep, greater than the start angle.</summary>
    public double EndAngleRadians { get; }

    /// <summary>Gets a value indicating whether the arc runs counter-clockwise in the world.</summary>
    public bool CounterClockwise { get; }
}
