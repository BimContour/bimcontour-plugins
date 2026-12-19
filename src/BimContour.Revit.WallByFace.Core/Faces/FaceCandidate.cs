using System;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     A plain snapshot of one solid face, so the face selection can be unit tested without Revit:
///     the area and the normal at the face centre, plus the data the side rules need — how the face
///     looks at the building and how large it is against the other faces of its element.
/// </summary>
public readonly struct FaceCandidate
{
    /// <summary>Creates the snapshot.</summary>
    /// <param name="areaSquareMeters">The face area in square metres.</param>
    /// <param name="normalX">The X component of the face normal at its centre.</param>
    /// <param name="normalY">The Y component of the face normal at its centre.</param>
    /// <param name="normalZ">The Z component of the face normal at its centre.</param>
    /// <param name="buildingSideDot">
    ///     The direction cosine between the face normal and the direction from the building centre to
    ///     the face centre (−1..1): positive when the face looks away from the building, negative when
    ///     it looks into the building. Only the side modes read it — and only its sign, so the value is
    ///     scale-free and a distant narrow return cannot outrank the main facade.
    /// </param>
    /// <param name="sizeShare">
    ///     The face area divided by the largest face area of the same element: the two big wall
    ///     faces are near 1, the end caps and rolled edges are far below. Only the side modes read it.
    /// </param>
    /// <param name="localFrontDot">
    ///     The dot product of the face normal and the element's local +Y (front) axis: 1 on the front
    ///     face, −1 on the back face, 0 on a side. Only the element-side modes read it.
    /// </param>
    /// <param name="localRightDot">
    ///     The dot product of the face normal and the element's local +X (right) axis: 1 on the right
    ///     face, −1 on the left face, 0 on the front and the back. Only the element-side modes read it.
    /// </param>
    public FaceCandidate(
        double areaSquareMeters,
        double normalX,
        double normalY,
        double normalZ,
        double buildingSideDot = 0,
        double sizeShare = 1,
        double localFrontDot = 0,
        double localRightDot = 0)
    {
        AreaSquareMeters = areaSquareMeters;
        NormalX = normalX;
        NormalY = normalY;
        NormalZ = normalZ;
        BuildingSideDot = buildingSideDot;
        SizeShare = sizeShare;
        LocalFrontDot = localFrontDot;
        LocalRightDot = localRightDot;
    }

    /// <summary>The face area in square metres.</summary>
    public double AreaSquareMeters { get; }

    /// <summary>The X component of the face normal at its centre.</summary>
    public double NormalX { get; }

    /// <summary>The Y component of the face normal at its centre.</summary>
    public double NormalY { get; }

    /// <summary>The Z component of the face normal at its centre.</summary>
    public double NormalZ { get; }

    /// <summary>
    ///     How the face looks at the building: positive when its normal points away from the building
    ///     centre, negative when it points to the centre. Zero means the side is ambiguous.
    /// </summary>
    public double BuildingSideDot { get; }

    /// <summary>The face area against the largest face area of the same element, 1 for the largest.</summary>
    public double SizeShare { get; }

    /// <summary>The dot product of the face normal and the element's local +Y (front) axis.</summary>
    public double LocalFrontDot { get; }

    /// <summary>The dot product of the face normal and the element's local +X (right) axis.</summary>
    public double LocalRightDot { get; }

    /// <summary>The length of the normal vector; Revit normals are unit length, a zero one is rejected.</summary>
    public double NormalLength => Math.Sqrt(NormalX * NormalX + NormalY * NormalY + NormalZ * NormalZ);
}
