using System;
using System.Collections.Generic;

namespace BimContour.Revit.SmartContour.Core.Geometry;

/// <summary>
///     A closed plan polygon with an outer loop and optional inner loops (openings). Every loop is
///     stored without the repeated closing point. Used as the source of the union outline: the
///     builder splits its edges, classifies the covered parts and stitches the free parts.
/// </summary>
public sealed class PlanPolygon
{
    /// <summary>Creates a polygon; loops are normalized by dropping consecutive duplicates and the closing point.</summary>
    /// <exception cref="ArgumentException">The outer loop has fewer than three distinct points.</exception>
    public PlanPolygon(long ownerId, IReadOnlyList<PlanPoint> outer, IReadOnlyList<IReadOnlyList<PlanPoint>>? holes = null)
    {
        if (outer is null) throw new ArgumentNullException(nameof(outer));

        var normalizedOuter = Normalize(outer);
        if (normalizedOuter.Count < 3)
            throw new ArgumentException("The outer loop must contain at least three distinct points.", nameof(outer));

        OwnerId = ownerId;
        Outer = normalizedOuter;

        if (holes is null || holes.Count == 0)
        {
            Holes = Array.Empty<IReadOnlyList<PlanPoint>>();
            return;
        }

        var normalizedHoles = new List<IReadOnlyList<PlanPoint>>(holes.Count);
        foreach (var hole in holes)
        {
            if (hole is null) continue;

            var normalizedHole = Normalize(hole);
            if (normalizedHole.Count >= 3) normalizedHoles.Add(normalizedHole);
        }

        Holes = normalizedHoles;
    }

    /// <summary>The document element this polygon belongs to.</summary>
    public long OwnerId { get; }

    /// <summary>The outer loop, counter-clockwise or clockwise; orientation is not required by the builder.</summary>
    public IReadOnlyList<PlanPoint> Outer { get; }

    /// <summary>The inner loops (openings).</summary>
    public IReadOnlyList<IReadOnlyList<PlanPoint>> Holes { get; }

    /// <summary>The net plan area: outer loop area minus the opening areas, square feet.</summary>
    public double Area
    {
        get
        {
            var area = Math.Abs(PlanarGeometry.SignedArea(Outer));
            foreach (var hole in Holes) area -= Math.Abs(PlanarGeometry.SignedArea(hole));
            return Math.Max(0.0, area);
        }
    }

    /// <summary>True when the point lies strictly inside the polygon material and outside its openings.</summary>
    public bool Contains(PlanPoint point)
    {
        if (!PlanarGeometry.IsPointInPolygon(point, Outer)) return false;

        foreach (var hole in Holes)
        {
            if (PlanarGeometry.IsPointInPolygon(point, hole)) return false;
        }

        return true;
    }

    /// <summary>
    ///     True when the point lies inside the material or within <paramref name="tolerance" /> of any
    ///     loop. The tolerance makes coverage probes next to an edge deterministic.
    /// </summary>
    public bool ContainsOrBoundary(PlanPoint point, double tolerance) =>
        Contains(point) || DistanceToBoundary(point) <= tolerance;

    /// <summary>The smallest distance from the point to the outer or an inner loop, feet.</summary>
    public double DistanceToBoundary(PlanPoint point)
    {
        var distance = DistanceToLoop(point, Outer);
        foreach (var hole in Holes) distance = Math.Min(distance, DistanceToLoop(point, hole));
        return distance;
    }

    /// <summary>Enumerates the outer and inner edges with sequential side indices.</summary>
    public IEnumerable<PlanEdge> EnumerateEdges()
    {
        var sideIndex = 0;
        for (var index = 0; index < Outer.Count; index++)
            yield return new PlanEdge(OwnerId, sideIndex++, Outer[index], Outer[(index + 1) % Outer.Count], false);

        foreach (var hole in Holes)
        {
            for (var index = 0; index < hole.Count; index++)
                yield return new PlanEdge(OwnerId, sideIndex++, hole[index], hole[(index + 1) % hole.Count], true);
        }
    }

    private static double DistanceToLoop(PlanPoint point, IReadOnlyList<PlanPoint> loop)
    {
        var distance = double.MaxValue;
        for (var index = 0; index < loop.Count; index++)
        {
            var next = (index + 1) % loop.Count;
            distance = Math.Min(distance, PlanarGeometry.DistanceToSegment(point, loop[index], loop[next]));
        }

        return distance;
    }

    private static IReadOnlyList<PlanPoint> Normalize(IReadOnlyList<PlanPoint> loop)
    {
        var result = new List<PlanPoint>(loop.Count);
        foreach (var point in loop)
        {
            if (result.Count > 0 && result[result.Count - 1].Equals(point)) continue;
            result.Add(point);
        }

        if (result.Count > 1 && result[0].Equals(result[result.Count - 1]))
            result.RemoveAt(result.Count - 1);

        return result;
    }
}
