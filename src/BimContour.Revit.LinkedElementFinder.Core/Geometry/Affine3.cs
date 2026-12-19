using System;

namespace BimContour.Revit.LinkedElementFinder.Core.Geometry;

/// <summary>
///     An affine transform in Revit's convention: a point maps to
///     <c>Origin + BasisX · x + BasisY · y + BasisZ · z</c>, exactly like
///     <c>Autodesk.Revit.DB.Transform.OfPoint</c>. The module converts the Revit
///     <c>Transform</c> (link-to-host, <c>GetTotalTransform</c>) into this value, so the corner
///     recursion that fits a section box over a rotated, mirrored or shared-coordinate-shifted link
///     is unit-testable.
/// </summary>
public readonly struct Affine3
{
    /// <summary>Initializes the transform from its origin and three basis vectors.</summary>
    public Affine3(Point3 origin, Point3 basisX, Point3 basisY, Point3 basisZ)
    {
        Origin = origin;
        BasisX = basisX;
        BasisY = basisY;
        BasisZ = basisZ;
    }

    /// <summary>The identity transform.</summary>
    public static Affine3 Identity => new(Point3.All(0), new Point3(1, 0, 0), new Point3(0, 1, 0), new Point3(0, 0, 1));

    public Point3 Origin { get; }

    public Point3 BasisX { get; }

    public Point3 BasisY { get; }

    public Point3 BasisZ { get; }

    /// <summary>Whether the transform maps every point to itself (no offset, unit axes).</summary>
    public bool IsIdentity =>
        Origin.Equals(Point3.All(0))
        && BasisX.Equals(new Point3(1, 0, 0))
        && BasisY.Equals(new Point3(0, 1, 0))
        && BasisZ.Equals(new Point3(0, 0, 1));

    /// <summary>Transforms a point.</summary>
    public Point3 TransformPoint(Point3 point) =>
        new(Origin.X + BasisX.X * point.X + BasisY.X * point.Y + BasisZ.X * point.Z,
            Origin.Y + BasisX.Y * point.X + BasisY.Y * point.Y + BasisZ.Y * point.Z,
            Origin.Z + BasisX.Z * point.X + BasisY.Z * point.Y + BasisZ.Z * point.Z);
}
