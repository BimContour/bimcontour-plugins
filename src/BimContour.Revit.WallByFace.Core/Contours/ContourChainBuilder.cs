using System;
using System.Collections.Generic;
using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>
///     Assembles the plan axes of the selected walls into closed contours: the wall ends are merged into
///     nodes within the endpoint tolerance, the walls are walked one after another, and every closed
///     walk becomes a <see cref="ContourLoop" /> normalized counter-clockwise. Free ends, branches and
///     degenerate walls are reported as issues instead of failing the whole run.
/// </summary>
public static class ContourChainBuilder
{
    private const double MinimumSegmentLength = 1e-6;

    /// <summary>Builds the contours of the selected walls.</summary>
    /// <param name="walls">The plan axes of the selected walls, in any order and direction.</param>
    /// <param name="endpointTolerance">
    ///     How far two wall ends may be apart and still be considered one node, feet.
    /// </param>
    /// <returns>
    ///     The closed contours, the open chains and the issues; an empty input produces an empty result.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="endpointTolerance" /> is not positive.</exception>
    public static ContourAnalysis Build(IReadOnlyList<WallSegmentSource> walls, double endpointTolerance)
    {
        if (walls is null) throw new ArgumentNullException(nameof(walls));
        if (endpointTolerance <= 0.0)
            throw new ArgumentOutOfRangeException(nameof(endpointTolerance), "Допуск сшивки должен быть положительным.");

        var issues = new List<ContourIssue>();
        var sources = new List<WallSegmentSource>();
        var seenWallIds = new HashSet<long>();
        foreach (var wall in walls)
        {
            if (wall is null) continue;

            if (!seenWallIds.Add(wall.WallId))
            {
                issues.Add(new ContourIssue(ContourIssueKind.DuplicateWall, wall.WallId));
                continue;
            }

            if (wall.Curve.Length <= MinimumSegmentLength)
            {
                issues.Add(new ContourIssue(ContourIssueKind.Degenerate, wall.WallId));
                continue;
            }

            sources.Add(wall);
        }

        if (sources.Count == 0)
            return new ContourAnalysis(
                Array.Empty<ContourLoop>(),
                Array.Empty<ContourChain>(),
                issues);

        var count = sources.Count;
        var nodePoints = new List<PlanPoint>();
        var startNodes = new int[count];
        var endNodes = new int[count];
        for (var index = 0; index < count; index++)
        {
            startNodes[index] = FindOrAddNode(nodePoints, sources[index].Curve.Start, endpointTolerance);
            endNodes[index] = FindOrAddNode(nodePoints, sources[index].Curve.End, endpointTolerance);
        }

        var adjacency = new List<List<int>>(nodePoints.Count);
        for (var node = 0; node < nodePoints.Count; node++) adjacency.Add(new List<int>());
        for (var index = 0; index < count; index++)
        {
            adjacency[startNodes[index]].Add(index);
            adjacency[endNodes[index]].Add(index);
        }

        foreach (var connections in adjacency)
        {
            if (connections.Count <= 2) continue;

            issues.Add(new ContourIssue(ContourIssueKind.Branch, sources[connections[0]].WallId));
        }

        var visited = new bool[count];
        var chains = new List<ContourChain>();
        var loops = new List<ContourLoop>();

        (List<(int Segment, bool Reversed)> Items, bool Closed) Walk(int firstSegment, bool firstReversed)
        {
            var items = new List<(int Segment, bool Reversed)> { (firstSegment, firstReversed) };
            visited[firstSegment] = true;

            var firstTail = firstReversed ? endNodes[firstSegment] : startNodes[firstSegment];
            var current = firstSegment;
            var reversed = firstReversed;
            var closed = false;

            while (true)
            {
                var head = reversed ? startNodes[current] : endNodes[current];
                if (head == firstTail && items.Count >= 2)
                {
                    closed = true;
                    break;
                }

                if (adjacency[head].Count != 2) break;

                var next = -1;
                var nextReversed = false;
                foreach (var candidate in adjacency[head])
                {
                    if (candidate == current || visited[candidate]) continue;

                    next = candidate;
                    nextReversed = startNodes[candidate] != head;
                    break;
                }

                if (next < 0) break;

                current = next;
                reversed = nextReversed;
                items.Add((current, reversed));
                visited[current] = true;
            }

            if (closed) return (items, true);

            // The walk started in the middle of an open chain: collect the walls behind the start too.
            var prefix = new List<(int Segment, bool Reversed)>();
            current = firstSegment;
            reversed = firstReversed;
            var junction = firstTail;
            while (true)
            {
                if (adjacency[junction].Count != 2) break;

                var previous = -1;
                var previousReversed = false;
                foreach (var candidate in adjacency[junction])
                {
                    if (candidate == current || visited[candidate]) continue;

                    previous = candidate;
                    previousReversed = startNodes[candidate] == junction;
                    break;
                }

                if (previous < 0) break;

                current = previous;
                reversed = previousReversed;
                prefix.Add((current, reversed));
                visited[current] = true;
                junction = reversed ? endNodes[current] : startNodes[current];
            }

            if (prefix.Count == 0) return (items, false);

            prefix.Reverse();
            prefix.AddRange(items);
            return (prefix, false);
        }

        void AddResult(List<(int Segment, bool Reversed)> items, bool closed)
        {
            if (items.Count == 0) return;

            var segments = new List<LoopSegment>(items.Count);
            foreach (var (segment, reversed) in items)
            {
                var source = sources[segment];
                var curve = reversed ? source.Curve.Reversed() : source.Curve;
                segments.Add(new LoopSegment(source, curve));
            }

            if (!closed)
            {
                chains.Add(new ContourChain(segments));
                issues.Add(new ContourIssue(ContourIssueKind.OpenChain, segments[0].Source.WallId));
                return;
            }

            if (segments.Count < 2)
            {
                issues.Add(new ContourIssue(ContourIssueKind.TooFewWalls, segments[0].Source.WallId));
                return;
            }

            loops.Add(new ContourLoop(segments).AsCounterClockwise());
        }

        // Open chains are walked from their free ends first, so each of them is collected completely.
        for (var index = 0; index < count; index++)
        {
            if (visited[index]) continue;

            var startFree = adjacency[startNodes[index]].Count == 1;
            var endFree = adjacency[endNodes[index]].Count == 1;
            if (!startFree && !endFree) continue;

            var (items, closed) = Walk(index, !startFree);
            AddResult(items, closed);
        }

        // The remaining walls belong to closed loops (all their nodes have exactly two connections).
        for (var index = 0; index < count; index++)
        {
            if (visited[index]) continue;

            var (items, closed) = Walk(index, false);
            AddResult(items, closed);
        }

        return new ContourAnalysis(loops, chains, issues);
    }

    private static int FindOrAddNode(List<PlanPoint> nodes, PlanPoint point, double tolerance)
    {
        for (var index = 0; index < nodes.Count; index++)
        {
            if (nodes[index].IsAlmostEqual(point, tolerance)) return index;
        }

        nodes.Add(point);
        return nodes.Count - 1;
    }
}
