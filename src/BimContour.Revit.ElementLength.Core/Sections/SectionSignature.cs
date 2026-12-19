using System;
using System.Collections.Generic;
using BimContour.Revit.ElementLength.Core.Geometry;

namespace BimContour.Revit.ElementLength.Core.Sections;

/// <summary>
///     The section signature of one element: the cross-section sizes (the spans of the point
///     projections on the second and third principal axes) and the section area, computed as
///     <c>volume / length</c> along the first principal axis. Identical profiles from different
///     families, lengths and rotations produce the same signature.
/// </summary>
public sealed class SectionSignature
{
    public SectionSignature(long elementId, double widthMm, double heightMm, double areaMm2, double volumeMm3, double lengthMm)
    {
        ElementId = elementId;
        WidthMm = widthMm;
        HeightMm = heightMm;
        AreaMm2 = areaMm2;
        VolumeMm3 = volumeMm3;
        LengthMm = lengthMm;
    }

    /// <summary>The element the signature was computed for.</summary>
    public long ElementId { get; }

    /// <summary>The section width in millimeters — the span on the second principal axis.</summary>
    public double WidthMm { get; }

    /// <summary>The section height in millimeters — the span on the third principal axis.</summary>
    public double HeightMm { get; }

    /// <summary>The section area in mm² — the element volume divided by its axis length.</summary>
    public double AreaMm2 { get; }

    /// <summary>The element's solid volume in mm³ — the sum the group's total mass is built from.</summary>
    public double VolumeMm3 { get; }

    /// <summary>
    ///     The element's length along its principal axis, in millimeters — the basis of the
    ///     «Масса по п.м.» variant. For a curved element this is the chord, not the arc.
    /// </summary>
    public double LengthMm { get; }

    /// <summary>
    ///     Computes the signature from the element's tessellated points (millimeters) and solid
    ///     volume (mm³). Returns <see langword="null" /> when the cloud is degenerate: no principal
    ///     axes, a near-zero axis length, or a non-positive volume.
    /// </summary>
    public static SectionSignature? From(long elementId, IReadOnlyList<Point3> points, double volumeMm3)
    {
        if (points is null) throw new ArgumentNullException(nameof(points));

        var axes = PrincipalAxes.Compute(points);
        if (axes is null) return null;

        var lengthMm = PrincipalAxes.ProjectionSpan(points, axes.Axis1);
        if (lengthMm < 1e-3) return null;
        if (volumeMm3 <= 0.0) return null;

        var widthMm = PrincipalAxes.ProjectionSpan(points, axes.Axis2);
        var heightMm = PrincipalAxes.ProjectionSpan(points, axes.Axis3);

        return new SectionSignature(elementId, widthMm, heightMm, volumeMm3 / lengthMm, volumeMm3, lengthMm);
    }
}
