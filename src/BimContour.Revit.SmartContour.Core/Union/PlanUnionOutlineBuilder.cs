using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.SmartContour.Core.Contours;
using BimContour.Revit.SmartContour.Core.Geometry;
using BimContour.Revit.SmartContour.Core.Settings;

namespace BimContour.Revit.SmartContour.Core.Union;

/// <summary>
///     Builds the outline of a union of plan polygons without a boolean library. Every source edge is
///     split at intersections with the other edges (the arrangement); each sub-edge is classified by
///     two probes offset from its midpoint — covered on both sides means an inner edge, otherwise it
///     is a free perimeter side. Coincident sub-edges are deduplicated, the free sides are stitched
///     into closed walks, the walks are nested to tell outer perimeters from openings, and every walk
///     is merged into straight lines. This is the pure core of the floor contour tool.
/// </summary>
public static class PlanUnionOutlineBuilder
{
    private const double MinimumSubEdgeLengthFt = 1e-9;
    private static readonly double BoundaryEpsilonFt = SmartContourUnits.MillimetersToFeet(0.01);

    /// <summary>
    ///     Builds the union outline of <paramref name="polygons" />. An empty input returns
    ///     <see cref="PlanUnionResult.Empty" />; no exception is thrown for degenerate geometry, the
    ///     degenerate parts simply do not reach the result.
    /// </summary>
    public static PlanUnionResult Build(
        IReadOnlyList<PlanPolygon> polygons,
        UnionContourOptions? options = null)
    {
        if (polygons is null) throw new ArgumentNullException(nameof(polygons));
        if (polygons.Count == 0) return PlanUnionResult.Empty;

        options ??= new UnionContourOptions();

        var edges = new List<PlanEdge>();
        foreach (var polygon in polygons)
        {
            foreach (var edge in polygon.EnumerateEdges())
            {
                if (!options.IncludeHoles && edge.IsHole) continue;
                edges.Add(edge);
            }
        }

        if (edges.Count == 0) return PlanUnionResult.Empty;

        var split = SplitEdges(edges, options.ArrangementToleranceFeet);
        var perimeter = new List<ContourSide>();
        var inner = new List<ContourSide>();
        foreach (var side in split)
        {
            if (IsCoveredOnBothSides(side.Start, side.End, polygons, options.ProbeOffsetFeet))
                inner.Add(side);
            else
                perimeter.Add(side);
        }

        var duplicates = Deduplicate(perimeter, options.DeduplicationToleranceFeet);
        duplicates += Deduplicate(inner, options.DeduplicationToleranceFeet);

        var walks = ContourStitcher.BuildClosedWalks(perimeter, options.SnapToleranceFeet, out var unclosed);
        walks = walks.OrderByDescending(walk => walk.Area).ToList();
        ClassifyHoles(walks, options.ProbeOffsetFeet);

        for (var index = 0; index < walks.Count; index++)
        {
            var walk = walks[index];
            walk.Groups = CollinearSideMerger.MergeAdjacentInOrder(
                walk.Sides,
                options.CollinearAngleToleranceDegrees,
                options.CollinearLateralToleranceFeet,
                walk.IsHole ? ContourGroupKind.Hole : ContourGroupKind.Perimeter,
                index);
        }

        var perimeterGroups = walks.Where(walk => !walk.IsHole).SelectMany(walk => walk.Groups).ToList();
        var holeGroups = walks.Where(walk => walk.IsHole).SelectMany(walk => walk.Groups).ToList();
        var innerGroups = CollinearSideMerger.MergeChains(
            inner,
            options.CollinearAngleToleranceDegrees,
            options.CollinearLateralToleranceFeet,
            options.CollinearGapToleranceFeet,
            ContourGroupKind.InnerEdge);

        return new PlanUnionResult(walks, perimeterGroups, holeGroups, innerGroups, unclosed, duplicates);
    }

    private static List<ContourSide> SplitEdges(IReadOnlyList<PlanEdge> edges, double toleranceFt)
    {
        var splitParameters = new List<List<double>>(edges.Count);
        for (var index = 0; index < edges.Count; index++) splitParameters.Add(new List<double>());

        for (var first = 0; first < edges.Count; first++)
        {
            for (var second = first + 1; second < edges.Count; second++)
            {
                var intersection = PlanarGeometry.ComputeIntersection(
                    edges[first].Start,
                    edges[first].End,
                    edges[second].Start,
                    edges[second].End,
                    toleranceFt);

                switch (intersection.Kind)
                {
                    case SegmentIntersectionKind.Proper:
                    case SegmentIntersectionKind.EndpointTouch:
                        if (intersection.Ta > 0.0 && intersection.Ta < 1.0) splitParameters[first].Add(intersection.Ta);
                        if (intersection.Tb > 0.0 && intersection.Tb < 1.0) splitParameters[second].Add(intersection.Tb);
                        break;
                    case SegmentIntersectionKind.CollinearOverlap:
                        splitParameters[first].Add(intersection.OverlapTa0);
                        splitParameters[first].Add(intersection.OverlapTa1);
                        splitParameters[second].Add(intersection.OverlapTb0);
                        splitParameters[second].Add(intersection.OverlapTb1);
                        break;
                }
            }
        }

        var result = new List<ContourSide>();
        for (var index = 0; index < edges.Count; index++)
        {
            var edge = edges[index];
            var parameters = MergeParameters(
                splitParameters[index],
                toleranceFt,
                edge.Start.DistanceTo(edge.End));
            var parts = PlanarGeometry.SplitByParams(edge.Start, edge.End, parameters);

            var subIndex = 0;
            foreach (var (start, end, _, _) in parts)
            {
                if (start.DistanceTo(end) < MinimumSubEdgeLengthFt) continue;
                result.Add(new ContourSide(edge.OwnerId, edge.SideIndex, subIndex++, start, end));
            }
        }

        return result;
    }

    private static List<double> MergeParameters(List<double> parameters, double toleranceFt, double lengthFt)
    {
        if (parameters.Count == 0) return parameters;

        parameters.Sort();
        var tolerance = lengthFt > 1e-12 ? toleranceFt / lengthFt : toleranceFt;
        var merged = new List<double>(parameters.Count);
        foreach (var parameter in parameters)
        {
            if (parameter <= tolerance || parameter >= 1.0 - tolerance) continue;
            if (merged.Count > 0 && parameter - merged[merged.Count - 1] < tolerance) continue;
            merged.Add(parameter);
        }

        return merged;
    }

    private static bool IsCoveredOnBothSides(
        PlanPoint start,
        PlanPoint end,
        IReadOnlyList<PlanPolygon> polygons,
        double probeOffsetFt)
    {
        var deltaX = end.X - start.X;
        var deltaY = end.Y - start.Y;
        var length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
        if (length <= 1e-12) return false;

        var normalX = -deltaY / length;
        var normalY = deltaX / length;
        var midpoint = new PlanPoint((start.X + end.X) / 2.0, (start.Y + end.Y) / 2.0);
        var firstProbe = new PlanPoint(midpoint.X + normalX * probeOffsetFt, midpoint.Y + normalY * probeOffsetFt);
        var secondProbe = new PlanPoint(midpoint.X - normalX * probeOffsetFt, midpoint.Y - normalY * probeOffsetFt);

        return IsCovered(firstProbe, polygons) && IsCovered(secondProbe, polygons);
    }

    private static bool IsCovered(PlanPoint point, IReadOnlyList<PlanPolygon> polygons)
    {
        foreach (var polygon in polygons)
        {
            if (polygon.ContainsOrBoundary(point, BoundaryEpsilonFt)) return true;
        }

        return false;
    }

    private static int Deduplicate(List<ContourSide> sides, double toleranceFt)
    {
        if (sides.Count < 2) return 0;

        var kept = new List<ContourSide>(sides.Count);
        var dropped = 0;
        foreach (var side in sides)
        {
            var duplicate = false;
            foreach (var existing in kept)
            {
                if (!SameSegment(existing, side, toleranceFt)) continue;
                duplicate = true;
                break;
            }

            if (duplicate)
            {
                dropped++;
                continue;
            }

            kept.Add(side);
        }

        sides.Clear();
        sides.AddRange(kept);
        return dropped;
    }

    private static bool SameSegment(ContourSide first, ContourSide second, double toleranceFt) =>
        (first.Start.IsCloseTo(second.Start, toleranceFt) && first.End.IsCloseTo(second.End, toleranceFt)) ||
        (first.Start.IsCloseTo(second.End, toleranceFt) && first.End.IsCloseTo(second.Start, toleranceFt));

    private static void ClassifyHoles(List<ContourWalk> walks, double probeOffsetFt)
    {
        for (var index = 0; index < walks.Count; index++)
        {
            var probe = InteriorProbe(walks[index], probeOffsetFt);
            var depth = 0;
            for (var other = 0; other < walks.Count; other++)
            {
                if (other == index) continue;
                if (PlanarGeometry.IsPointInPolygon(probe, walks[other].Vertices)) depth++;
            }

            walks[index].IsHole = depth % 2 == 1;
        }
    }

    private static PlanPoint InteriorProbe(ContourWalk walk, double probeOffsetFt)
    {
        var side = walk.Sides[0];
        for (var index = 1; index < walk.Sides.Count; index++)
        {
            if (walk.Sides[index].Length > side.Length) side = walk.Sides[index];
        }

        var deltaX = side.End.X - side.Start.X;
        var deltaY = side.End.Y - side.Start.Y;
        var length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
        if (length <= 1e-12) return side.Start;

        // The walk is clockwise, so its interior lies to the right of every directed side.
        var normalX = deltaY / length;
        var normalY = -deltaX / length;
        var offset = Math.Min(
            Math.Max(probeOffsetFt, SmartContourUnits.MillimetersToFeet(1.0)),
            length * 0.25);
        var midpoint = new PlanPoint((side.Start.X + side.End.X) / 2.0, (side.Start.Y + side.End.Y) / 2.0);
        return new PlanPoint(midpoint.X + normalX * offset, midpoint.Y + normalY * offset);
    }
}
