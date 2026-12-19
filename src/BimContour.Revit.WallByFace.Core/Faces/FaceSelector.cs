using System;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     Decides whether a face becomes a wall. Pure math over <see cref="FaceCandidate" />, so the same
///     rule is unit tested outside Revit and applied to real faces by the Revit layer.
/// </summary>
public static class FaceSelector
{
    /// <summary>
    ///     Tells whether the face matches the rule. The direction modes accept a face whose normal looks
    ///     along the chosen direction within the angle and whose area is large enough; vertical faces
    ///     never match a down/up direction. The building-side modes accept the big wall-like faces that
    ///     look away from (exterior) or to (interior) the building centre. The element-side modes accept
    ///     the big wall-like faces that look along the chosen local axis of the element (its front,
    ///     back, left or right side).
    /// </summary>
    /// <param name="face">The face snapshot.</param>
    /// <param name="rule">The face rule.</param>
    public static bool IsSelected(FaceCandidate face, FaceRule rule)
    {
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        if (face.AreaSquareMeters < rule.MinAreaSquareMeters) return false;
        if (face.AreaSquareMeters <= 0) return false;

        var length = face.NormalLength;
        if (length < 1e-9) return false;

        if (rule.IsLocalMode) return IsLocalSelected(face, rule, length);

        return rule.IsSideMode
            ? IsSideSelected(face, rule, length)
            : IsDirectionSelected(face, rule, length);
    }

    private static bool IsDirectionSelected(FaceCandidate face, FaceRule rule, double length)
    {
        var dot = face.NormalZ / length;
        if (rule.Mode == FaceMode.Down) dot = -dot;

        // Clamp the cosine: floating point math may push an aligned normal slightly past 1.
        var cosine = Math.Min(Math.Max(dot, -1), 1);
        var angle = Math.Acos(cosine) * 180.0 / Math.PI;
        return angle <= rule.MaxAngleDegrees + 1e-6;
    }

    private static bool IsSideSelected(FaceCandidate face, FaceRule rule, double length)
    {
        // Only the two big faces of an element are its walls: end caps, top/bottom caps and rolled
        // edges are a fraction of their area and would build stray wall pieces.
        if (face.SizeShare < FaceRule.MinimumSizeShare) return false;

        // The side modes build vertical walls: a horizontal face is a slab top or bottom, and a
        // noticeably slanted face is a soffit, which the direction modes build by face.
        if (Math.Abs(face.NormalZ) / length > FaceRule.MaximumSideNormalZ) return false;

        // A face whose centre sits exactly at the building centre has no side; skip the ambiguity.
        if (Math.Abs(face.BuildingSideDot) < 1e-9) return false;

        var exterior = face.BuildingSideDot > 0;
        return rule.Mode == FaceMode.Exterior
            ? exterior
            : !exterior;
    }

    /// <summary>
    ///     The element-side modes keep the same wall-like face requirements and add one: the face has
    ///     to look along the requested local axis within about 45°, so a return that looks along the
    ///     other axis is not the front, back, left or right side of the element.
    /// </summary>
    private static bool IsLocalSelected(FaceCandidate face, FaceRule rule, double length)
    {
        if (face.SizeShare < FaceRule.MinimumSizeShare) return false;
        if (Math.Abs(face.NormalZ) / length > FaceRule.MaximumSideNormalZ) return false;

        var alignment = rule.Mode switch
        {
            FaceMode.Front => face.LocalFrontDot,
            FaceMode.Back => -face.LocalFrontDot,
            FaceMode.Right => face.LocalRightDot,
            FaceMode.Left => -face.LocalRightDot,
            _ => double.NegativeInfinity
        };

        return alignment >= FaceRule.LocalAxisMinimumDot;
    }
}
