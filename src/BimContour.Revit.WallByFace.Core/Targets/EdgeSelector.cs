using System;

namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     Decides whether an edge becomes a hosted profile. Pure math over <see cref="EdgeCandidate" />, so
///     the same rule is unit tested outside Revit and applied to the real edges of a roof or a floor by
///     the Revit layer.
/// </summary>
public static class EdgeSelector
{
    /// <summary>
    ///     Tells whether the edge matches the rule. The bottom mode accepts an edge whose both endpoints
    ///     lie at the minimum elevation of the element (within the rule tolerance) — the eave line a
    ///     fascia and a gutter run along. The contour mode accepts every non-vertical edge: a vertical
    ///     side of a solid has no horizontal projection, and Revit rejects it for a hosted sweep. Both
    ///     modes skip edges shorter than the rule minimum.
    /// </summary>
    /// <param name="edge">The edge snapshot.</param>
    /// <param name="rule">The edge rule.</param>
    /// <param name="elementMinimumZMeters">
    ///     The lowest elevation of the source element, in metres — <c>element.get_BoundingBox(null).Min.Z</c>
    ///     converted from feet. Only the bottom mode reads it; a <see langword="null" /> value (the
    ///     element has no bounding box) selects nothing in that mode.
    /// </param>
    public static bool IsSelected(EdgeCandidate edge, EdgeRule rule, double? elementMinimumZMeters = null)
    {
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        if (edge.LengthMeters < rule.MinimumLengthMeters) return false;
        if (edge.LengthMeters <= 0) return false;

        return rule.Mode == EdgeMode.Bottom
            ? IsBottomEdge(edge, rule, elementMinimumZMeters)
            : IsContourEdge(edge, rule);
    }

    /// <summary>
    ///     The bottom (eave) edges: both endpoints sit at the lowest elevation of the element. A rake
    ///     edge of a roof climbs from the eave to the ridge, so it never matches; the eave edges of a
    ///     gable roof match on both sides.
    /// </summary>
    private static bool IsBottomEdge(EdgeCandidate edge, EdgeRule rule, double? elementMinimumZMeters)
    {
        if (elementMinimumZMeters is null) return false;

        var minimumZ = elementMinimumZMeters.Value;
        return Math.Abs(edge.StartZ - minimumZ) <= rule.ToleranceMeters
               && Math.Abs(edge.EndZ - minimumZ) <= rule.ToleranceMeters;
    }

    /// <summary>
    ///     The contour edges: every edge with a horizontal projection longer than the tolerance. A
    ///     vertical side edge of a solid projects to a point and is rejected by this check; Revit would
    ///     reject it as well.
    /// </summary>
    private static bool IsContourEdge(EdgeCandidate edge, EdgeRule rule) => edge.HorizontalLength > rule.ToleranceMeters;
}
