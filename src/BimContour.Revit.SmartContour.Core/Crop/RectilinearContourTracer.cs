using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Crop;

/// <summary>
///     Builds a single closed rectilinear contour around a set of plan boxes. The pipeline expands
///     every box by the padding, snaps near-coincident faces together, connects disconnected clusters
///     with thin L-shaped bridges (Revit accepts one crop loop only), rasterizes the union on a
///     boolean grid, traces the boundary edges, keeps the loop of the largest real area and drops
///     collinear vertices. Short steps are removed afterwards by
///     <see cref="RectilinearStepSimplifier" />, always outward, so the contour only grows.
///     The tracer has no Revit types and is unit tested in the Core test project.
/// </summary>
public static class RectilinearContourTracer
{
    private const int CoordinateDecimals = 5;

    /// <summary>Minimum half-width of a cluster bridge, about 10 mm in feet.</summary>
    private static readonly double MinBridgeHalfFt = SmartContourUnits.MillimetersToFeet(10.0);

    /// <summary>
    ///     Traces the contour around <paramref name="boxes" />, each expanded by
    ///     <paramref name="paddingFt" />. <paramref name="mergeToleranceFt" /> snaps faces closer
    ///     than the tolerance to one coordinate (gaps close, steps shorter than the tolerance
    ///     disappear); <paramref name="minEdgeFt" /> removes remaining short steps outward. Returns
    ///     an empty result when no closed contour can be built.
    /// </summary>
    public static RectilinearContourResult Trace(
        IReadOnlyList<PlanBox> boxes,
        double paddingFt,
        double mergeToleranceFt = 0.0,
        double minEdgeFt = 0.0)
    {
        if (boxes is null || boxes.Count == 0) return RectilinearContourResult.Empty;

        var merged = SnapBoxes(Expand(boxes, paddingFt), mergeToleranceFt);
        var expanded = ConnectClusters(merged, paddingFt);
        var (xs, ys) = ExtractCoordinates(expanded);
        if (xs.Length < 2 || ys.Length < 2) return RectilinearContourResult.Empty;

        if ((long)(xs.Length - 1) * (ys.Length - 1) > SmartContourDefaults.MaxGridCells)
            return new RectilinearContourResult(BoundingRectangleContour(expanded), true);

        var grid = BuildGrid(expanded, xs, ys);
        var edgeMap = BuildEdgeMap(grid, xs.Length - 1, ys.Length - 1);
        if (edgeMap.Count == 0) return RectilinearContourResult.Empty;

        var outer = SelectLargest(TraceAll(edgeMap), xs, ys);
        if (outer is null) return RectilinearContourResult.Empty;

        var polygon = Simplify(outer);
        var coordinates = polygon.Select(point => new PlanPoint(xs[point.X], ys[point.Y])).ToList();
        return new RectilinearContourResult(RectilinearStepSimplifier.Simplify(coordinates, minEdgeFt), false);
    }

    private static IReadOnlyList<PlanBox> Expand(IReadOnlyList<PlanBox> boxes, double padding) =>
        boxes.Select(box => new PlanBox(box.MinX - padding, box.MinY - padding, box.MaxX + padding, box.MaxY + padding)).ToList();

    private static IReadOnlyList<PlanBox> SnapBoxes(IReadOnlyList<PlanBox> boxes, double tolerance)
    {
        if (tolerance <= 0.0 || boxes.Count == 0) return boxes;

        var snapX = BuildSnapMap(boxes.SelectMany(box => new[] { Round(box.MinX), Round(box.MaxX) }), tolerance);
        var snapY = BuildSnapMap(boxes.SelectMany(box => new[] { Round(box.MinY), Round(box.MaxY) }), tolerance);

        var result = new List<PlanBox>(boxes.Count);
        foreach (var box in boxes)
        {
            var minX = snapX[Round(box.MinX)];
            var maxX = snapX[Round(box.MaxX)];
            var minY = snapY[Round(box.MinY)];
            var maxY = snapY[Round(box.MaxY)];

            if (minX >= maxX)
            {
                minX = Round(box.MinX);
                maxX = Round(box.MaxX);
            }

            if (minY >= maxY)
            {
                minY = Round(box.MinY);
                maxY = Round(box.MaxY);
            }

            result.Add(new PlanBox(minX, minY, maxX, maxY));
        }

        return result;
    }

    private static Dictionary<double, double> BuildSnapMap(IEnumerable<double> coordinates, double tolerance)
    {
        var sorted = new SortedSet<double>(coordinates).ToArray();
        var map = new Dictionary<double, double>(sorted.Length);
        var index = 0;
        while (index < sorted.Length)
        {
            var next = index + 1;
            while (next < sorted.Length && sorted[next] - sorted[next - 1] <= tolerance) next++;

            var representative = Round(Average(sorted, index, next));
            for (var coordinate = index; coordinate < next; coordinate++) map[sorted[coordinate]] = representative;
            index = next;
        }

        return map;
    }

    private static double Average(double[] values, int from, int to)
    {
        var sum = 0.0;
        for (var index = from; index < to; index++) sum += values[index];
        return sum / (to - from);
    }

    private static (double[] Xs, double[] Ys) ExtractCoordinates(IReadOnlyList<PlanBox> boxes)
    {
        var xSet = new SortedSet<double>();
        var ySet = new SortedSet<double>();
        foreach (var box in boxes)
        {
            xSet.Add(Round(box.MinX));
            xSet.Add(Round(box.MaxX));
            ySet.Add(Round(box.MinY));
            ySet.Add(Round(box.MaxY));
        }

        return (xSet.ToArray(), ySet.ToArray());
    }

    private static IReadOnlyList<PlanPoint> BoundingRectangleContour(IReadOnlyList<PlanBox> boxes)
    {
        var minX = double.MaxValue;
        var minY = double.MaxValue;
        var maxX = double.MinValue;
        var maxY = double.MinValue;
        foreach (var box in boxes)
        {
            minX = Math.Min(minX, box.MinX);
            minY = Math.Min(minY, box.MinY);
            maxX = Math.Max(maxX, box.MaxX);
            maxY = Math.Max(maxY, box.MaxY);
        }

        return new[]
        {
            new PlanPoint(minX, minY),
            new PlanPoint(maxX, minY),
            new PlanPoint(maxX, maxY),
            new PlanPoint(minX, maxY)
        };
    }

    private static bool[,] BuildGrid(IReadOnlyList<PlanBox> boxes, double[] xs, double[] ys)
    {
        var xIndex = Index(xs);
        var yIndex = Index(ys);
        var grid = new bool[xs.Length - 1, ys.Length - 1];
        foreach (var box in boxes)
            FillCells(grid, xIndex[Round(box.MinX)], xIndex[Round(box.MaxX)], yIndex[Round(box.MinY)], yIndex[Round(box.MaxY)]);

        return grid;
    }

    private static void FillCells(bool[,] grid, int x0, int x1, int y0, int y1)
    {
        for (var column = x0; column < x1; column++)
        {
            for (var row = y0; row < y1; row++) grid[column, row] = true;
        }
    }

    private static Dictionary<double, int> Index(double[] coordinates)
    {
        var index = new Dictionary<double, int>(coordinates.Length);
        for (var position = 0; position < coordinates.Length; position++) index[coordinates[position]] = position;
        return index;
    }

    private static Dictionary<(int X, int Y), (int X, int Y)> BuildEdgeMap(bool[,] grid, int columns, int rows)
    {
        var map = new Dictionary<(int X, int Y), (int X, int Y)>();
        AddHorizontalEdges(grid, columns, rows, map);
        AddVerticalEdges(grid, columns, rows, map);
        return map;
    }

    private static void AddHorizontalEdges(
        bool[,] grid,
        int columns,
        int rows,
        Dictionary<(int X, int Y), (int X, int Y)> map)
    {
        for (var row = 0; row <= rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var below = row > 0 && grid[column, row - 1];
                var above = row < rows && grid[column, row];
                if (below && !above) map[(column, row)] = (column + 1, row);
                if (above && !below) map[(column + 1, row)] = (column, row);
            }
        }
    }

    private static void AddVerticalEdges(
        bool[,] grid,
        int columns,
        int rows,
        Dictionary<(int X, int Y), (int X, int Y)> map)
    {
        for (var column = 0; column <= columns; column++)
        {
            for (var row = 0; row < rows; row++)
            {
                var left = column > 0 && grid[column - 1, row];
                var right = column < columns && grid[column, row];
                if (right && !left) map[(column, row)] = (column, row + 1);
                if (left && !right) map[(column, row + 1)] = (column, row);
            }
        }
    }

    private static List<List<(int X, int Y)>> TraceAll(Dictionary<(int X, int Y), (int X, int Y)> edgeMap)
    {
        var visited = new HashSet<(int X, int Y)>();
        var loops = new List<List<(int X, int Y)>>();
        foreach (var key in edgeMap.Keys)
        {
            if (!visited.Add(key)) continue;

            var loop = new List<(int X, int Y)>();
            var current = key;
            do
            {
                loop.Add(current);
                visited.Add(current);
                current = edgeMap[current];
            }
            while (current != key);

            loops.Add(loop);
        }

        return loops;
    }

    private static List<(int X, int Y)>? SelectLargest(
        List<List<(int X, int Y)>> loops,
        double[] xs,
        double[] ys)
    {
        List<(int X, int Y)>? best = null;
        var bestArea = -1.0;
        foreach (var loop in loops)
        {
            var area = Math.Abs(SignedArea(loop, xs, ys));
            if (area <= bestArea) continue;

            bestArea = area;
            best = loop;
        }

        return best;
    }

    private static IReadOnlyList<PlanBox> ConnectClusters(IReadOnlyList<PlanBox> boxes, double paddingFt)
    {
        var clusters = GroupByOverlap(boxes);
        if (clusters.Count <= 1) return boxes;

        var halfWidth = Math.Max(paddingFt, MinBridgeHalfFt);
        var result = new List<PlanBox>(boxes);
        var connected = new List<int> { 0 };
        var remaining = new List<int>(Enumerable.Range(1, clusters.Count - 1));

        while (remaining.Count > 0)
        {
            var (cluster, first, second) = NearestPair(clusters, connected, remaining);
            result.AddRange(BridgeRects(first, second, halfWidth));
            connected.Add(cluster);
            remaining.Remove(cluster);
        }

        return result;
    }

    private static List<List<PlanBox>> GroupByOverlap(IReadOnlyList<PlanBox> boxes)
    {
        var count = boxes.Count;
        var parent = new int[count];
        for (var index = 0; index < count; index++) parent[index] = index;

        for (var first = 0; first < count; first++)
        {
            for (var second = first + 1; second < count; second++)
            {
                if (boxes[first].IntersectsWith(boxes[second])) parent[Find(parent, first)] = Find(parent, second);
            }
        }

        var groups = new Dictionary<int, List<PlanBox>>();
        for (var index = 0; index < count; index++)
        {
            var root = Find(parent, index);
            if (!groups.TryGetValue(root, out var list)) groups[root] = list = new List<PlanBox>();
            list.Add(boxes[index]);
        }

        return groups.Values.ToList();
    }

    private static int Find(int[] parent, int index)
    {
        while (parent[index] != index)
        {
            parent[index] = parent[parent[index]];
            index = parent[index];
        }

        return index;
    }

    private static (int Cluster, PlanBox First, PlanBox Second) NearestPair(
        List<List<PlanBox>> clusters,
        List<int> connected,
        List<int> remaining)
    {
        var bestDistance = double.MaxValue;
        var bestCluster = remaining[0];
        var bestFirst = default(PlanBox);
        var bestSecond = default(PlanBox);
        foreach (var candidate in remaining)
        {
            foreach (var connectedCluster in connected)
            {
                foreach (var connectedBox in clusters[connectedCluster])
                {
                    foreach (var candidateBox in clusters[candidate])
                    {
                        var distance = CenterDistanceSquared(connectedBox, candidateBox);
                        if (distance >= bestDistance) continue;

                        bestDistance = distance;
                        bestCluster = candidate;
                        bestFirst = connectedBox;
                        bestSecond = candidateBox;
                    }
                }
            }
        }

        return (bestCluster, bestFirst, bestSecond);
    }

    private static List<PlanBox> BridgeRects(PlanBox first, PlanBox second, double halfWidth)
    {
        var firstCenter = first.Center;
        var secondCenter = second.Center;
        return new List<PlanBox>
        {
            new(
                Math.Min(firstCenter.X, secondCenter.X),
                firstCenter.Y - halfWidth,
                Math.Max(firstCenter.X, secondCenter.X),
                firstCenter.Y + halfWidth),
            new(
                secondCenter.X - halfWidth,
                Math.Min(firstCenter.Y, secondCenter.Y),
                secondCenter.X + halfWidth,
                Math.Max(firstCenter.Y, secondCenter.Y))
        };
    }

    private static double CenterDistanceSquared(PlanBox first, PlanBox second)
    {
        var deltaX = first.Center.X - second.Center.X;
        var deltaY = first.Center.Y - second.Center.Y;
        return deltaX * deltaX + deltaY * deltaY;
    }

    private static double SignedArea(List<(int X, int Y)> loop, double[] xs, double[] ys)
    {
        var sum = 0.0;
        for (var index = 0; index < loop.Count; index++)
        {
            var current = loop[index];
            var next = loop[(index + 1) % loop.Count];
            sum += xs[current.X] * ys[next.Y] - xs[next.X] * ys[current.Y];
        }

        return sum / 2.0;
    }

    private static List<(int X, int Y)> Simplify(List<(int X, int Y)> polygon)
    {
        var result = new List<(int X, int Y)>();
        for (var index = 0; index < polygon.Count; index++)
        {
            var previous = polygon[(index - 1 + polygon.Count) % polygon.Count];
            var current = polygon[index];
            var next = polygon[(index + 1) % polygon.Count];
            var collinear = (previous.X == current.X && current.X == next.X) ||
                            (previous.Y == current.Y && current.Y == next.Y);
            if (!collinear) result.Add(current);
        }

        return result;
    }

    private static double Round(double value) => Math.Round(value, CoordinateDecimals);
}
