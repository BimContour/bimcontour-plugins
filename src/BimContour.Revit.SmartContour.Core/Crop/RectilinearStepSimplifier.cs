using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Crop;

/// <summary>
///     Removes short «step» edges from a rectilinear contour. An edge shorter than the threshold is
///     collapsed to the level of one of its endpoints; of the two variants the one with the larger
///     polygon area wins, so the merge always goes outward and the contour never loses coverage.
///     Coordinates are taken from the existing grid, so face equality stays exact. The input is a
///     closed rectilinear loop without collinear vertices, as produced by
///     <see cref="RectilinearContourTracer" />.
/// </summary>
public static class RectilinearStepSimplifier
{
    /// <summary>
    ///     Returns the contour without edges shorter than <paramref name="minEdgeFt" />. Short edges
    ///     are removed one at a time, always the shortest, until none remain or the next collapse
    ///     would leave fewer than four vertices. A non-positive threshold or a contour shorter than
    ///     four vertices is returned unchanged.
    /// </summary>
    public static IReadOnlyList<PlanPoint> Simplify(IReadOnlyList<PlanPoint> polygon, double minEdgeFt)
    {
        if (polygon is null) throw new ArgumentNullException(nameof(polygon));
        if (minEdgeFt <= 0.0 || polygon.Count < 4) return polygon;

        var current = RemoveCollinear(new List<PlanPoint>(polygon));
        var guard = current.Count * 4;
        while (guard-- > 0)
        {
            var edge = IndexOfShortestEdgeBelow(current, minEdgeFt);
            if (edge < 0) break;

            var collapsed = RemoveCollinear(CollapseOutward(current, edge));
            if (collapsed.Count < 4) break;
            current = collapsed;
        }

        return current;
    }

    private static int IndexOfShortestEdgeBelow(List<PlanPoint> polygon, double minEdgeFt)
    {
        var best = -1;
        var bestLength = minEdgeFt;
        for (var index = 0; index < polygon.Count; index++)
        {
            var length = EdgeLength(polygon[index], polygon[(index + 1) % polygon.Count]);
            if (length >= bestLength) continue;

            bestLength = length;
            best = index;
        }

        return best;
    }

    private static double EdgeLength(PlanPoint first, PlanPoint second) =>
        first.X == second.X ? Math.Abs(first.Y - second.Y) : Math.Abs(first.X - second.X);

    private static List<PlanPoint> CollapseOutward(List<PlanPoint> polygon, int edge)
    {
        var toFirst = Collapse(polygon, edge, true);
        var toSecond = Collapse(polygon, edge, false);
        return Math.Abs(SignedArea(toFirst)) >= Math.Abs(SignedArea(toSecond)) ? toFirst : toSecond;
    }

    private static List<PlanPoint> Collapse(List<PlanPoint> polygon, int edge, bool toFirstVertex)
    {
        var count = polygon.Count;
        var firstIndex = edge;
        var secondIndex = (edge + 1) % count;
        var previousIndex = (edge - 1 + count) % count;
        var nextIndex = (edge + 2) % count;
        var first = polygon[firstIndex];
        var second = polygon[secondIndex];
        var previous = polygon[previousIndex];
        var next = polygon[nextIndex];
        var vertical = first.X == second.X;

        var moveIndex = toFirstVertex ? nextIndex : previousIndex;
        var moved = MovedVertex(vertical, toFirstVertex, first, second, previous, next);

        var result = new List<PlanPoint>(count - 1);
        for (var index = 0; index < count; index++)
        {
            if (index == firstIndex || index == secondIndex) continue;
            result.Add(index == moveIndex ? moved : polygon[index]);
        }

        return result;
    }

    private static PlanPoint MovedVertex(
        bool vertical,
        bool toFirstVertex,
        PlanPoint first,
        PlanPoint second,
        PlanPoint previous,
        PlanPoint next)
    {
        if (toFirstVertex) return vertical ? new PlanPoint(next.X, first.Y) : new PlanPoint(first.X, next.Y);
        return vertical ? new PlanPoint(previous.X, second.Y) : new PlanPoint(second.X, previous.Y);
    }

    private static List<PlanPoint> RemoveCollinear(List<PlanPoint> polygon)
    {
        var deduplicated = Deduplicate(polygon);
        var result = new List<PlanPoint>(deduplicated.Count);
        for (var index = 0; index < deduplicated.Count; index++)
        {
            var previous = deduplicated[(index - 1 + deduplicated.Count) % deduplicated.Count];
            var current = deduplicated[index];
            var next = deduplicated[(index + 1) % deduplicated.Count];
            var collinear = (previous.X == current.X && current.X == next.X) ||
                            (previous.Y == current.Y && current.Y == next.Y);
            if (!collinear) result.Add(current);
        }

        return result;
    }

    private static List<PlanPoint> Deduplicate(List<PlanPoint> polygon)
    {
        var result = new List<PlanPoint>(polygon.Count);
        foreach (var point in polygon)
        {
            if (result.Count > 0 && result[result.Count - 1].Equals(point)) continue;
            result.Add(point);
        }

        while (result.Count > 1 && result[0].Equals(result[result.Count - 1]))
            result.RemoveAt(result.Count - 1);

        return result;
    }

    private static double SignedArea(List<PlanPoint> polygon)
    {
        var sum = 0.0;
        for (var index = 0; index < polygon.Count; index++)
        {
            var current = polygon[index];
            var next = polygon[(index + 1) % polygon.Count];
            sum += current.X * next.Y - next.X * current.Y;
        }

        return sum / 2.0;
    }
}
