using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Contours;

/// <summary>
///     Merges adjacent collinear contour sides into continuous lines. The perimeter merge follows the
///     walk order and then closes the ring cyclically, so a run split by the start-vertex convention
///     becomes one line. Inner edges arrive in arbitrary order and direction, so they are grown greedily
///     into chains: a side attaches to the first chain end it continues within the gap tolerance.
/// </summary>
public static class CollinearSideMerger
{
    /// <summary>
    ///     Merges the sides of one walk, which are already directed along the walk. Adjacency means
    ///     neighbouring positions of the list; a stitching gap within the snap tolerance is not
    ///     checked. The cyclic phase merges the last and the first group when the start-vertex
    ///     convention split a run there.
    /// </summary>
    public static List<ContourGroup> MergeAdjacentInOrder(
        IReadOnlyList<ContourSide> sides,
        double angleToleranceDeg,
        double lateralToleranceFt,
        ContourGroupKind kind,
        int walkIndex)
    {
        if (sides is null) throw new ArgumentNullException(nameof(sides));

        var groups = new List<ContourGroup>();
        if (sides.Count == 0) return groups;

        foreach (var side in sides)
        {
            if (groups.Count > 0 && IsCollinearExtension(groups[groups.Count - 1], side, angleToleranceDeg, lateralToleranceFt))
            {
                var last = groups[groups.Count - 1];
                groups[groups.Count - 1] = Create(last.Start, side.End, Append(last.Sides, side), kind, walkIndex);
            }
            else
            {
                groups.Add(Create(side.Start, side.End, new List<ContourSide> { side }, kind, walkIndex));
            }
        }

        while (groups.Count >= 2)
        {
            var mergeable = FindMergeablePair(groups, angleToleranceDeg, lateralToleranceFt);
            if (mergeable < 0) return groups;

            var next = (mergeable + 1) % groups.Count;
            var merged = Create(
                groups[mergeable].Start,
                groups[next].End,
                Append(groups[mergeable].Sides, groups[next].Sides),
                kind,
                walkIndex);

            if (next == 0)
            {
                groups.RemoveAt(groups.Count - 1);
                groups[0] = merged;
            }
            else
            {
                groups[mergeable] = merged;
                groups.RemoveAt(next);
            }
        }

        return groups;
    }

    /// <summary>
    ///     Merges inner edges of arbitrary order and direction into collinear chains. A side is
    ///     attached to the first suitable end of the first suitable chain; an attachment that would
    ///     close the chain into a ring is rejected, because a zero-length line cannot be built.
    /// </summary>
    public static List<ContourGroup> MergeChains(
        IReadOnlyList<ContourSide> sides,
        double angleToleranceDeg,
        double lateralToleranceFt,
        double gapToleranceFt,
        ContourGroupKind kind)
    {
        if (sides is null) throw new ArgumentNullException(nameof(sides));

        var chains = new List<List<ContourSide>>();
        foreach (var side in sides)
        {
            if (!TryAttachToChain(side, chains, angleToleranceDeg, lateralToleranceFt, gapToleranceFt))
                chains.Add(new List<ContourSide> { side });
        }

        var groups = new List<ContourGroup>(chains.Count);
        foreach (var chain in chains)
            groups.Add(Create(chain[0].Start, chain[chain.Count - 1].End, chain, kind, -1));

        return groups;
    }

    private static bool TryAttachToChain(
        ContourSide side,
        List<List<ContourSide>> chains,
        double angleToleranceDeg,
        double lateralToleranceFt,
        double gapToleranceFt)
    {
        foreach (var chain in chains)
        {
            var chainStart = chain[0].Start;
            var chainEnd = chain[chain.Count - 1].End;

            if (chainEnd.DistanceTo(side.Start) <= gapToleranceFt &&
                IsCollinearExtension(chainStart, chainEnd, side.Start, side.End, angleToleranceDeg, lateralToleranceFt) &&
                !ClosesRing(chainStart, side.End, gapToleranceFt))
            {
                chain.Add(side);
                return true;
            }

            if (chainEnd.DistanceTo(side.End) <= gapToleranceFt &&
                IsCollinearExtension(chainStart, chainEnd, side.End, side.Start, angleToleranceDeg, lateralToleranceFt) &&
                !ClosesRing(chainStart, side.Start, gapToleranceFt))
            {
                ContourStitcher.ReverseSide(side);
                chain.Add(side);
                return true;
            }

            if (chainStart.DistanceTo(side.End) <= gapToleranceFt &&
                IsCollinearExtension(chainStart, chainEnd, side.Start, side.End, angleToleranceDeg, lateralToleranceFt) &&
                !ClosesRing(side.Start, chainEnd, gapToleranceFt))
            {
                chain.Insert(0, side);
                return true;
            }

            if (chainStart.DistanceTo(side.Start) <= gapToleranceFt &&
                IsCollinearExtension(chainStart, chainEnd, side.End, side.Start, angleToleranceDeg, lateralToleranceFt) &&
                !ClosesRing(side.End, chainEnd, gapToleranceFt))
            {
                ContourStitcher.ReverseSide(side);
                chain.Insert(0, side);
                return true;
            }
        }

        return false;
    }

    private static bool IsCollinearExtension(
        ContourGroup group,
        ContourSide side,
        double angleToleranceDeg,
        double lateralToleranceFt) =>
        IsCollinearExtension(group.Start, group.End, side.Start, side.End, angleToleranceDeg, lateralToleranceFt);

    private static bool IsCollinearExtension(
        ContourGroup first,
        ContourGroup second,
        double angleToleranceDeg,
        double lateralToleranceFt) =>
        IsCollinearExtension(first.Start, first.End, second.Start, second.End, angleToleranceDeg, lateralToleranceFt);

    private static bool IsCollinearExtension(
        PlanPoint lineStart,
        PlanPoint lineEnd,
        PlanPoint sideStart,
        PlanPoint sideEnd,
        double angleToleranceDeg,
        double lateralToleranceFt)
    {
        var lineDirection = lineEnd - lineStart;
        var sideDirection = sideEnd - sideStart;
        if (IsDegenerate(lineDirection) || IsDegenerate(sideDirection)) return false;
        if (PlanarGeometry.AngleDegrees(lineDirection, sideDirection) > angleToleranceDeg) return false;

        return PlanarGeometry.PerpendicularDistance(lineStart, lineDirection, sideStart) <= lateralToleranceFt &&
               PlanarGeometry.PerpendicularDistance(lineStart, lineDirection, sideEnd) <= lateralToleranceFt;
    }

    private static int FindMergeablePair(
        List<ContourGroup> groups,
        double angleToleranceDeg,
        double lateralToleranceFt)
    {
        for (var index = 0; index < groups.Count; index++)
        {
            if (IsCollinearExtension(groups[index], groups[(index + 1) % groups.Count], angleToleranceDeg, lateralToleranceFt))
                return index;
        }

        return -1;
    }

    private static bool ClosesRing(PlanPoint start, PlanPoint end, double gapToleranceFt) =>
        start.DistanceTo(end) <= gapToleranceFt;

    private static bool IsDegenerate(PlanPoint direction) =>
        direction.X * direction.X + direction.Y * direction.Y <= 1e-24;

    private static ContourGroup Create(
        PlanPoint start,
        PlanPoint end,
        IReadOnlyList<ContourSide> sides,
        ContourGroupKind kind,
        int walkIndex) => new(start, end, sides, kind, walkIndex);

    private static List<ContourSide> Append(IReadOnlyList<ContourSide> sides, ContourSide side)
    {
        var result = new List<ContourSide>(sides.Count + 1);
        result.AddRange(sides);
        result.Add(side);
        return result;
    }

    private static List<ContourSide> Append(IReadOnlyList<ContourSide> first, IReadOnlyList<ContourSide> second)
    {
        var result = new List<ContourSide>(first.Count + second.Count);
        result.AddRange(first);
        result.AddRange(second);
        return result;
    }
}
