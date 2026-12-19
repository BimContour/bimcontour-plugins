using System;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     The geometry fingerprint of one element the comparison keeps: the bounds of its solids in
///     millimetres and their total volume in cubic metres. Parameters are not part of it, so the
///     fingerprint answers only the question «did the geometry itself change».
/// </summary>
public sealed class ElementGeometry
{
    /// <summary>
    ///     The geometry of an element that was read and has no geometric representation at all, for
    ///     example a room read outside a 3D view. Two such elements are considered geometry-equal:
    ///     there is nothing that could have changed.
    /// </summary>
    public static ElementGeometry None { get; } = new();

    private ElementGeometry()
    {
        Bounds = default;
        VolumeCubicMeters = 0;
    }

    /// <summary>Creates the fingerprint of an element that has geometry.</summary>
    /// <param name="bounds">The bounds of every solid of the element, in millimetres.</param>
    /// <param name="volumeCubicMeters">The total volume of the element's solids, cubic metres.</param>
    public ElementGeometry(GeometryBounds bounds, double volumeCubicMeters)
    {
        Bounds = bounds;
        VolumeCubicMeters = volumeCubicMeters < 0 ? 0 : volumeCubicMeters;
        HasGeometry = true;
    }

    /// <summary>Whether the element has a geometric representation.</summary>
    public bool HasGeometry { get; }

    /// <summary>The bounds of the element's solids, in millimetres; zeros for <see cref="None" />.</summary>
    public GeometryBounds Bounds { get; }

    /// <summary>The total volume of the element's solids, in cubic metres.</summary>
    public double VolumeCubicMeters { get; }

    /// <inheritdoc />
    public override string ToString() => HasGeometry
        ? $"{Bounds.MinX:0.###},{Bounds.MinY:0.###},{Bounds.MinZ:0.###} … {Bounds.MaxX:0.###},{Bounds.MaxY:0.###},{Bounds.MaxZ:0.###} ({VolumeCubicMeters:0.###} m³)"
        : "no geometry";
}
