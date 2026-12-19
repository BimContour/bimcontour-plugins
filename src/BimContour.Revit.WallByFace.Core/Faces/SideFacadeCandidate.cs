using System;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     One facade of a source element in the single-wall modes, reduced to what the choice of the
///     single wall needs: the wall area it would give and how directly it looks at the requested side —
///     the side of the building or the side of the element's own local axes.
/// </summary>
public readonly struct SideFacadeCandidate
{
    /// <summary>
    ///     How much the alignment of a facade with the requested side may add to its score: a facade that
    ///     looks exactly at the side scores 20 % above the same facade at a right angle to it. The weight
    ///     is deliberately small — the area decides the main facade, the alignment only breaks a close
    ///     tie (a cassette return, an angled leg of a corner piece).
    /// </summary>
    public const double AlignmentWeight = 0.2;

    /// <summary>Creates the facade candidate.</summary>
    /// <param name="areaSquareMeters">The total area of the coplanar faces of the facade, in square metres.</param>
    /// <param name="sideDot">
    ///     How directly the facade looks at the requested side, as a direction cosine (−1..1): for the
    ///     building-side modes, the cosine between the face normals and the directions from the building
    ///     centre; for the element-side modes, the dot product of the face normals and the requested
    ///     local axis. The sign is negative for the interior side, so only its magnitude is compared.
    /// </param>
    public SideFacadeCandidate(double areaSquareMeters, double sideDot)
    {
        AreaSquareMeters = areaSquareMeters;
        SideDot = sideDot;
    }

    /// <summary>The total area of the coplanar faces of the facade, in square metres.</summary>
    public double AreaSquareMeters { get; }

    /// <summary>How directly the facade looks at the requested side of the building or of the element.</summary>
    public double SideDot { get; }

    /// <summary>
    ///     The facade score: the area, plus a small bonus for a facade that looks directly at the
    ///     requested side. The area leads, so the main facade of a cassette always beats its narrow
    ///     returns and the wide main face of a panel beats its end faces — the distance from the building
    ///     centre must not decide the wall, only the geometry of the element itself. The bonus breaks a
    ///     close tie: of two equally large legs of a corner piece the one looking at the requested side
    ///     wins.
    /// </summary>
    public double Score => AreaSquareMeters * (1.0 + AlignmentWeight * Math.Abs(SideDot));
}
