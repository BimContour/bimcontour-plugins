using System;
using System.Collections.Generic;

namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     Chooses the single facade a source element becomes a wall on in the single-wall modes — the
///     building-side and the element-side modes. An element may have more than one big face looking at
///     the requested side: the returns of a metal cassette, both legs of a corner piece, the frame of an
///     opening sash. A wall on every one of them gives an element two walls — a corner pair instead of
///     one wall behind the panel.
/// </summary>
public static class SideFacadeSelector
{
    /// <summary>
    ///     Ranks the facades of one element, the main facade first: the one the wall should follow. The
    ///     caller tries the facades in that order until one wall is built, so one element gives at most
    ///     one wall; the runner-up is only a fallback for a facade the wall cannot follow (no flat bottom
    ///     edge, for instance).
    /// </summary>
    /// <param name="facades">The facades of one element, in the geometry order.</param>
    /// <returns>The indices of <paramref name="facades" />, best facade first.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="facades" /> is <see langword="null" />.</exception>
    public static IReadOnlyList<int> Rank(IReadOnlyList<SideFacadeCandidate> facades)
    {
        if (facades is null) throw new ArgumentNullException(nameof(facades));

        var order = new List<int>(facades.Count);
        for (var index = 0; index < facades.Count; index++) order.Add(index);

        order.Sort((first, second) =>
        {
            var score = facades[second].Score.CompareTo(facades[first].Score);

            // Equal scores keep the geometry order, so the same element always gives the same wall.
            return score != 0 ? score : first.CompareTo(second);
        });

        return order;
    }
}
