using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     Groups the selected edges into chains, so one profile element is created per chain instead of one
///     per edge. Two edges belong to one chain when any of their endpoints coincide within the given
///     tolerance; chains are the connected components of that relation, so a chain is a polyline of the
///     element contour and its segments are created by a single reference array.
/// </summary>
public static class EdgeChainBuilder
{
    /// <summary>
    ///     Builds the chains of the edges. Every edge belongs to exactly one chain; an edge with no
    ///     neighbour is a chain of its own — its profile is also created by a one-reference array.
    ///     The chains are ordered by their smallest edge index, so the same input always gives the same
    ///     creation order.
    /// </summary>
    /// <param name="edges">The selected edges, in the geometry order.</param>
    /// <param name="toleranceMeters">How far two endpoints may deviate and still count as one corner.</param>
    /// <returns>The chains, each with its edge indices ascending.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="edges" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="toleranceMeters" /> is not a finite number.</exception>
    public static IReadOnlyList<EdgeChain> Build(IReadOnlyList<EdgeCandidate> edges, double toleranceMeters)
    {
        if (edges is null) throw new ArgumentNullException(nameof(edges));
        if (double.IsNaN(toleranceMeters) || double.IsInfinity(toleranceMeters))
            throw new ArgumentOutOfRangeException(nameof(toleranceMeters));

        var tolerance = Math.Max(toleranceMeters, 0);
        var parents = new int[edges.Count];
        for (var index = 0; index < parents.Length; index++) parents[index] = index;

        for (var first = 0; first < edges.Count; first++)
        {
            for (var second = first + 1; second < edges.Count; second++)
            {
                if (!ShareEndpoint(edges[first], edges[second], tolerance)) continue;

                Union(parents, first, second);
            }
        }

        var groups = new Dictionary<int, List<int>>();
        for (var index = 0; index < edges.Count; index++)
        {
            var root = Find(parents, index);
            if (!groups.TryGetValue(root, out var group))
            {
                group = new List<int>();
                groups.Add(root, group);
            }

            group.Add(index);
        }

        return groups.Values
            .Select(group => new EdgeChain(group))
            .OrderBy(chain => chain.EdgeIndices[0])
            .ToList();
    }

    /// <summary>
    ///     Tells whether the two edges have a common endpoint: a corner of the solid where the segments
    ///     of one profile join.
    /// </summary>
    private static bool ShareEndpoint(EdgeCandidate first, EdgeCandidate second, double tolerance) =>
        EndpointsMatch(first.StartX, first.StartY, first.StartZ, second.StartX, second.StartY, second.StartZ, tolerance)
        || EndpointsMatch(first.StartX, first.StartY, first.StartZ, second.EndX, second.EndY, second.EndZ, tolerance)
        || EndpointsMatch(first.EndX, first.EndY, first.EndZ, second.StartX, second.StartY, second.StartZ, tolerance)
        || EndpointsMatch(first.EndX, first.EndY, first.EndZ, second.EndX, second.EndY, second.EndZ, tolerance);

    /// <summary>Tells whether the two points coincide within the tolerance.</summary>
    private static bool EndpointsMatch(
        double firstX,
        double firstY,
        double firstZ,
        double secondX,
        double secondY,
        double secondZ,
        double tolerance)
    {
        var dx = firstX - secondX;
        var dy = firstY - secondY;
        var dz = firstZ - secondZ;
        return dx * dx + dy * dy + dz * dz <= tolerance * tolerance;
    }

    /// <summary>The root of the set an edge belongs to.</summary>
    private static int Find(int[] parents, int index)
    {
        while (parents[index] != index)
        {
            parents[index] = parents[parents[index]];
            index = parents[index];
        }

        return index;
    }

    /// <summary>Joins the sets of the two edges.</summary>
    private static void Union(int[] parents, int first, int second)
    {
        var firstRoot = Find(parents, first);
        var secondRoot = Find(parents, second);
        if (firstRoot == secondRoot) return;

        parents[secondRoot] = firstRoot;
    }
}
