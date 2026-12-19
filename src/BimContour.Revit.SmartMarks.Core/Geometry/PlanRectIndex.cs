using System;
using System.Collections.Generic;

namespace BimContour.Revit.SmartMarks.Core.Geometry;

/// <summary>
///     A tiny uniform grid over obstacle rectangles. The planner probes thousands of candidate positions;
///     testing every obstacle for every candidate would be too slow on a dense plan, so each probe looks
///     only at the cells the candidate overlaps.
/// </summary>
public sealed class PlanRectIndex
{
    private readonly double _cellSize;
    private readonly Dictionary<long, List<int>> _cells = new();
    private readonly List<PlanRect> _rects = new();

    /// <summary>Creates an index whose cells are <paramref name="cellSize" /> millimetres wide.</summary>
    public PlanRectIndex(double cellSize)
    {
        if (cellSize <= 0.0) throw new ArgumentOutOfRangeException(nameof(cellSize));
        _cellSize = cellSize;
    }

    /// <summary>The number of indexed rectangles.</summary>
    public int Count => _rects.Count;

    /// <summary>Adds a rectangle and returns its index.</summary>
    public int Add(PlanRect rect)
    {
        var index = _rects.Count;
        _rects.Add(rect);

        var minX = Cell(rect.MinX);
        var maxX = Cell(rect.MaxX);
        var minY = Cell(rect.MinY);
        var maxY = Cell(rect.MaxY);
        for (var x = minX; x <= maxX; x++)
            for (var y = minY; y <= maxY; y++)
            {
                var key = Key(x, y);
                if (!_cells.TryGetValue(key, out var bucket))
                {
                    bucket = new List<int>();
                    _cells[key] = bucket;
                }

                bucket.Add(index);
            }

        return index;
    }

    /// <summary>
    ///     Appends the indices of rectangles that overlap <paramref name="query" />. The caller's list
    ///     is not cleared; the same rectangle can be reported once only.
    /// </summary>
    public void Query(PlanRect query, List<int> results, HashSet<int>? seen = null)
    {
        if (results is null) throw new ArgumentNullException(nameof(results));

        var minX = Cell(query.MinX);
        var maxX = Cell(query.MaxX);
        var minY = Cell(query.MinY);
        var maxY = Cell(query.MaxY);
        for (var x = minX; x <= maxX; x++)
            for (var y = minY; y <= maxY; y++)
            {
                if (!_cells.TryGetValue(Key(x, y), out var bucket)) continue;

                foreach (var index in bucket)
                {
                    if (seen is not null && !seen.Add(index)) continue;
                    if (_rects[index].IntersectsWith(query)) results.Add(index);
                }
            }
    }

    /// <summary>The rectangle at <paramref name="index" />.</summary>
    public PlanRect this[int index] => _rects[index];

    private long Key(int x, int y) => ((long)x << 32) ^ (uint)y;

    private int Cell(double value)
    {
        var cell = Math.Floor(value / _cellSize);
        if (cell > int.MaxValue) return int.MaxValue;
        if (cell < int.MinValue) return int.MinValue;
        return (int)cell;
    }
}
