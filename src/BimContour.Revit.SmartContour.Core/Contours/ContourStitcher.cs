using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Contours;

/// <summary>
///     Stitches the free plan sides of a union into closed walks. The chain continues with the side
///     whose start or end is nearest to the current chain end within the snap tolerance; a tie keeps
///     the first side in the input order. A chain of at least three sides that returns to its start
///     is a walk: it is oriented clockwise on the plan and rotated so the first vertex is the
///     «minimum X among maximum Y» point — the anchor convention of the dimensioning pipeline.
///     Chains that do not close are counted and dropped. The input records are mutated: stitching
///     reverses a side that is attached by its end.
/// </summary>
public static class ContourStitcher
{
    /// <summary>Builds the closed walks and reports the number of sides left outside them.</summary>
    public static List<ContourWalk> BuildClosedWalks(
        IReadOnlyList<ContourSide> sides,
        double snapToleranceFt,
        out int unclosedSideCount)
    {
        if (sides is null) throw new ArgumentNullException(nameof(sides));

        var walks = new List<ContourWalk>();
        unclosedSideCount = 0;
        if (sides.Count == 0) return walks;

        var remaining = new List<ContourSide>(sides);
        while (remaining.Count > 0)
        {
            var chain = new List<ContourSide> { remaining[0] };
            remaining.RemoveAt(0);
            chain[0].Reversed = false;

            while (TryFindNearestEndpoint(remaining, chain[chain.Count - 1].End, snapToleranceFt, out var index, out var useEnd))
            {
                var side = remaining[index];
                remaining.RemoveAt(index);
                if (useEnd) ReverseSide(side);
                chain.Add(side);
            }

            var closed = chain.Count >= 3 &&
                         chain[chain.Count - 1].End.IsCloseTo(chain[0].Start, snapToleranceFt);
            if (!closed)
            {
                unclosedSideCount += chain.Count;
                continue;
            }

            EnsureClockwise(chain);
            RotateToStartConvention(chain, snapToleranceFt);
            walks.Add(new ContourWalk(chain));
        }

        return walks;
    }

    /// <summary>Reverses a side: swaps its ends and toggles the reversed flag.</summary>
    public static void ReverseSide(ContourSide side)
    {
        (side.Start, side.End) = (side.End, side.Start);
        side.Reversed = !side.Reversed;
    }

    private static bool TryFindNearestEndpoint(
        List<ContourSide> remaining,
        PlanPoint point,
        double toleranceFt,
        out int index,
        out bool useEnd)
    {
        index = -1;
        useEnd = false;
        var best = toleranceFt;
        for (var candidate = 0; candidate < remaining.Count; candidate++)
        {
            var side = remaining[candidate];
            var toStart = point.DistanceTo(side.Start);
            var toEnd = point.DistanceTo(side.End);
            var distance = Math.Min(toStart, toEnd);
            if (distance >= best) continue;

            best = distance;
            index = candidate;
            useEnd = toEnd < toStart;
        }

        return index >= 0;
    }

    private static void EnsureClockwise(List<ContourSide> walk)
    {
        if (PlanarGeometry.SignedArea(GetVertices(walk)) <= 0.0) return;

        walk.Reverse();
        foreach (var side in walk) ReverseSide(side);
    }

    private static void RotateToStartConvention(List<ContourSide> walk, double toleranceFt)
    {
        var startIndex = FindStartVertexIndex(walk, toleranceFt);
        if (startIndex <= 0) return;

        var rotated = new List<ContourSide>(walk.Count);
        rotated.AddRange(walk.GetRange(startIndex, walk.Count - startIndex));
        rotated.AddRange(walk.GetRange(0, startIndex));
        walk.Clear();
        walk.AddRange(rotated);
    }

    private static int FindStartVertexIndex(List<ContourSide> walk, double toleranceFt)
    {
        var best = 0;
        for (var index = 1; index < walk.Count; index++)
        {
            var current = walk[index].Start;
            var bestPoint = walk[best].Start;
            if (current.Y > bestPoint.Y + toleranceFt ||
                (Math.Abs(current.Y - bestPoint.Y) <= toleranceFt && current.X < bestPoint.X))
            {
                best = index;
            }
        }

        return best;
    }

    private static List<PlanPoint> GetVertices(List<ContourSide> walk)
    {
        var vertices = new List<PlanPoint>(walk.Count);
        foreach (var side in walk) vertices.Add(side.Start);
        return vertices;
    }
}
