using System;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     Which faces of a source element become walls: the faces whose normal looks close enough to the
///     chosen direction and whose area is large enough (the soffit rule), or the faces that look at
///     the chosen side of the building (the wall rule).
/// </summary>
public sealed class FaceRule
{
    /// <summary>The largest angle a face normal may deviate from the chosen direction, in degrees.</summary>
    public const double MaximumAngleDegrees = 89;

    /// <summary>
    ///     The smallest share of an element's largest face a side-mode face must have: the two big
    ///     faces of a wall, a panel or a wall-shaped generic model are near 1, while its end caps and
    ///     rolled edges are far smaller and must not become walls.
    /// </summary>
    public const double MinimumSizeShare = 0.25;

    /// <summary>
    ///     The largest vertical component of a side-mode face normal: a face flatter than this is a
    ///     slab top/bottom, not a wall side. A wall built by the side rule is a vertical wall, so a
    ///     noticeably slanted face is not a side face either — soffits keep to the direction modes.
    /// </summary>
    public const double MaximumSideNormalZ = 0.17;

    /// <summary>
    ///     The smallest alignment of a face normal with the requested local axis of the element (its
    ///     +Y, −Y, +X or −X): a face counts as the front, back, left or right side only when it looks
    ///     along that axis within about 45°. A perpendicular return looks along another axis and is
    ///     not a side of the requested kind.
    /// </summary>
    public const double LocalAxisMinimumDot = 0.7;

    /// <summary>Creates the rule.</summary>
    /// <param name="mode">The face direction or the building side of the walls to build.</param>
    /// <param name="maxAngleDegrees">
    ///     The largest deviation from the direction a soffit face may have, in degrees; the default
    ///     accepts a 45° sloped surface, the typical overhang lining. Only the direction modes use it.
    /// </param>
    /// <param name="minAreaSquareMeters">
    ///     The smallest face area accepted, in square metres; tiny rolled edges and end caps are
    ///     skipped, a whole lining face is not.
    /// </param>
    public FaceRule(FaceMode mode, double maxAngleDegrees = 60, double minAreaSquareMeters = 0.05)
    {
        if (double.IsNaN(maxAngleDegrees) || double.IsInfinity(maxAngleDegrees))
            throw new ArgumentOutOfRangeException(nameof(maxAngleDegrees));
        if (double.IsNaN(minAreaSquareMeters) || double.IsInfinity(minAreaSquareMeters))
            throw new ArgumentOutOfRangeException(nameof(minAreaSquareMeters));

        Mode = mode;
        MaxAngleDegrees = Math.Min(Math.Max(maxAngleDegrees, 0), MaximumAngleDegrees);
        MinAreaSquareMeters = Math.Max(minAreaSquareMeters, 0);
    }

    /// <summary>The face direction, the building side or the element side of the walls to build.</summary>
    public FaceMode Mode { get; }

    /// <summary>Whether the rule selects faces by the soffit direction they look along.</summary>
    public bool IsDirectionMode => Mode == FaceMode.Down || Mode == FaceMode.Up;

    /// <summary>Whether the rule selects faces by the side of the building they look at.</summary>
    public bool IsSideMode => Mode == FaceMode.Exterior || Mode == FaceMode.Interior;

    /// <summary>Whether the rule selects faces by the side of the element's own local axes.</summary>
    public bool IsLocalMode => Mode is FaceMode.Front or FaceMode.Back or FaceMode.Left or FaceMode.Right;

    /// <summary>Whether the rule builds one wall per element, outside the main face of the element.</summary>
    public bool IsWallMode => IsSideMode || IsLocalMode;

    /// <summary>
    ///     The largest deviation from the chosen direction a soffit face may have, in degrees; unused
    ///     by the side modes.
    /// </summary>
    public double MaxAngleDegrees { get; }

    /// <summary>The smallest face area accepted, in square metres.</summary>
    public double MinAreaSquareMeters { get; }
}
