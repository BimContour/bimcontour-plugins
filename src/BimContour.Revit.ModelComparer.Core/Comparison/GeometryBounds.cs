using System;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     The axis-aligned bounds of an element's geometry in millimetres. The comparison reads the
///     bounds of every solid of an element as one box, so a moved, rotated or resized element
///     changes at least one of the six coordinates.
/// </summary>
public readonly struct GeometryBounds
{
    /// <summary>Creates bounds from two opposite corners.</summary>
    /// <param name="minX">The first corner's X coordinate, millimetres.</param>
    /// <param name="minY">The first corner's Y coordinate, millimetres.</param>
    /// <param name="minZ">The first corner's Z coordinate, millimetres.</param>
    /// <param name="maxX">The opposite corner's X coordinate, millimetres.</param>
    /// <param name="maxY">The opposite corner's Y coordinate, millimetres.</param>
    /// <param name="maxZ">The opposite corner's Z coordinate, millimetres.</param>
    public GeometryBounds(double minX, double minY, double minZ, double maxX, double maxY, double maxZ)
    {
        MinX = Math.Min(minX, maxX);
        MinY = Math.Min(minY, maxY);
        MinZ = Math.Min(minZ, maxZ);
        MaxX = Math.Max(minX, maxX);
        MaxY = Math.Max(minY, maxY);
        MaxZ = Math.Max(minZ, maxZ);
    }

    /// <summary>The smallest X coordinate, millimetres.</summary>
    public double MinX { get; }

    /// <summary>The smallest Y coordinate, millimetres.</summary>
    public double MinY { get; }

    /// <summary>The smallest Z coordinate, millimetres.</summary>
    public double MinZ { get; }

    /// <summary>The largest X coordinate, millimetres.</summary>
    public double MaxX { get; }

    /// <summary>The largest Y coordinate, millimetres.</summary>
    public double MaxY { get; }

    /// <summary>The largest Z coordinate, millimetres.</summary>
    public double MaxZ { get; }

    /// <summary>The size along X, millimetres.</summary>
    public double SizeX => MaxX - MinX;

    /// <summary>The size along Y, millimetres.</summary>
    public double SizeY => MaxY - MinY;

    /// <summary>The size along Z, millimetres.</summary>
    public double SizeZ => MaxZ - MinZ;

    /// <summary>The box that contains both bounds.</summary>
    /// <param name="other">The bounds to include.</param>
    public GeometryBounds Union(GeometryBounds other) => new(
        Math.Min(MinX, other.MinX),
        Math.Min(MinY, other.MinY),
        Math.Min(MinZ, other.MinZ),
        Math.Max(MaxX, other.MaxX),
        Math.Max(MaxY, other.MaxY),
        Math.Max(MaxZ, other.MaxZ));
}
