using System;
using System.Collections.Generic;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Dimensions;

/// <summary>
///     Plans dimension chains along the sides of a contour walk. The first side of a chain defines
///     the local frame: X runs along the side, Y points left of X (outward for a clockwise walk).
///     Sides that continue the chain add ticks; a side that turns away ends the chain unless it is a
///     short jog followed by a continuation in the chain direction. The chain line is parallel to the
///     first side and offset outward from the highest contour point. Grid axes perpendicular to the
///     chain become end anchors: an axis outside the span extends the line, an axis inside the span
///     adds a tick without moving the ends.
/// </summary>
public static class DimensionChainPlanner
{
    /// <summary>
    ///     Builds the chain plans for one ordered contour walk. An empty input returns an empty list;
    ///     a degenerate input side is treated as a direction break and never throws.
    /// </summary>
    public static List<DimensionChainPlan> Build(
        IReadOnlyList<PlanSegment> sides,
        IReadOnlyList<PlanSegment> axes,
        DimensionChainOptions options)
    {
        if (sides is null) throw new ArgumentNullException(nameof(sides));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var plans = new List<DimensionChainPlan>();
        if (sides.Count == 0) return plans;

        var chainMaxLength = options.ChainMaxLengthFeet;
        var offset = options.ChainOffsetFeet;
        var zeroTolerance = options.ZeroSegmentToleranceFeet;
        var directionTolerance = options.DirectionToleranceDegrees;
        var jogMaxLength = options.JogMaxLengthFeet;

        ChainState? chain = null;
        for (var index = 0; index < sides.Count; index++)
        {
            var side = sides[index];

            if (chain is null)
            {
                chain = ChainState.Start(side.Start, side.End, index);
                chain.AddTick(side.Start, index - 1, zeroTolerance);
            }
            else if (!chain.ContinuesInDirection(side.Start, side.End, directionTolerance))
            {
                var lastJog = TryAbsorbJogRun(
                    sides,
                    chain,
                    index,
                    jogMaxLength,
                    chainMaxLength,
                    zeroTolerance,
                    directionTolerance);

                if (lastJog >= 0)
                {
                    chain.AddTick(side.Start, index - 1, zeroTolerance);
                    for (var jog = lastJog; jog >= index; jog--)
                        chain.AddTick(sides[jog].End, jog, zeroTolerance);

                    index = lastJog;
                }
                else
                {
                    AddPlan(plans, chain, offset, zeroTolerance);
                    chain = ChainState.Start(side.Start, side.End, index);
                    chain.AddTick(side.Start, index - 1, zeroTolerance);
                }
            }
            else
            {
                var startProjection = chain.ProjectX(side.Start);
                if (startProjection < -zeroTolerance || startProjection >= chainMaxLength)
                {
                    AddPlan(plans, chain, offset, zeroTolerance);
                    chain = ChainState.Start(side.Start, side.End, index);
                    chain.AddTick(side.Start, index - 1, zeroTolerance);
                }
                else
                {
                    chain.AddTick(side.Start, index - 1, zeroTolerance);
                }
            }

            var endProjection = chain.ProjectX(side.End);
            if (endProjection >= chainMaxLength)
            {
                chain.AddTick(side.End, index, zeroTolerance);
                AddPlan(plans, chain, offset, zeroTolerance);
                chain = index + 1 < sides.Count
                    ? ChainState.StartAtPoint(side.End, sides[index + 1], index + 1)
                    : null;
                chain?.AddTick(side.End, index, zeroTolerance);
            }
            else if (endProjection < -zeroTolerance)
            {
                AddPlan(plans, chain, offset, zeroTolerance);
                chain = ChainState.Start(side.Start, side.End, index);
                chain.AddTick(side.Start, index - 1, zeroTolerance);
                chain.AddTick(side.End, index, zeroTolerance);
            }
            else
            {
                chain.AddTick(side.End, index, zeroTolerance);
            }
        }

        if (chain is not null) AddPlan(plans, chain, offset, zeroTolerance);

        if (options.UseAxisAnchors && axes.Count > 0)
        {
            foreach (var plan in plans)
                AddAxisAnchors(plan, axes, zeroTolerance, options.PerpendicularToleranceDegrees);
        }

        return plans;
    }

    private static int TryAbsorbJogRun(
        IReadOnlyList<PlanSegment> sides,
        ChainState chain,
        int jogIndex,
        double jogMaxLengthFt,
        double chainMaxLengthFt,
        double zeroSegmentToleranceFt,
        double directionToleranceDeg)
    {
        if (jogMaxLengthFt <= 0.0 || jogIndex + 1 >= sides.Count) return -1;

        var lastJog = -1;
        for (var index = jogIndex; index < sides.Count; index++)
        {
            var side = sides[index];
            if (chain.ContinuesInDirection(side.Start, side.End, directionToleranceDeg)) return lastJog;
            if (side.Length > jogMaxLengthFt) return -1;

            var startProjection = chain.ProjectX(side.Start);
            var endProjection = chain.ProjectX(side.End);
            if (startProjection < -zeroSegmentToleranceFt || endProjection < -zeroSegmentToleranceFt)
                return -1;
            if (startProjection >= chainMaxLengthFt || endProjection >= chainMaxLengthFt)
                return -1;

            lastJog = index;
        }

        return -1;
    }

    private static void AddPlan(
        List<DimensionChainPlan> plans,
        ChainState chain,
        double chainOffsetFt,
        double zeroSegmentToleranceFt)
    {
        var plan = chain.Close(chainOffsetFt, zeroSegmentToleranceFt);
        if (plan is not null) plans.Add(plan);
    }

    private static void AddAxisAnchors(
        DimensionChainPlan plan,
        IReadOnlyList<PlanSegment> axes,
        double zeroSegmentToleranceFt,
        double perpendicularToleranceDeg)
    {
        var start = plan.LineStart;
        var deltaX = plan.LineEnd.X - start.X;
        var deltaY = plan.LineEnd.Y - start.Y;
        var length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
        if (length <= 1e-12) return;

        var ux = deltaX / length;
        var uy = deltaY / length;
        var minCos = Math.Cos((90.0 - perpendicularToleranceDeg) * Math.PI / 180.0);

        var startAnchor = FindNearestAxis(axes, start, ux, uy, minCos, 0.0, zeroSegmentToleranceFt, -1);
        var endAnchor = FindNearestAxis(axes, start, ux, uy, minCos, length, zeroSegmentToleranceFt, -1);

        if (startAnchor.Index >= 0 && startAnchor.Index == endAnchor.Index)
        {
            if (Math.Abs(startAnchor.Parameter) <= Math.Abs(endAnchor.Parameter - length))
            {
                endAnchor = FindNearestAxis(
                    axes,
                    start,
                    ux,
                    uy,
                    minCos,
                    length,
                    zeroSegmentToleranceFt,
                    startAnchor.Index);
            }
            else
            {
                startAnchor = FindNearestAxis(
                    axes,
                    start,
                    ux,
                    uy,
                    minCos,
                    0.0,
                    zeroSegmentToleranceFt,
                    endAnchor.Index);
            }
        }

        if (startAnchor.Index >= 0)
            InsertAnchor(plan, start, ux, uy, startAnchor.Parameter, startAnchor.Index);
        if (endAnchor.Index >= 0)
            InsertAnchor(plan, start, ux, uy, endAnchor.Parameter, endAnchor.Index);

        plan.LineStart = plan.Points[0].Point;
        plan.LineEnd = plan.Points[plan.Points.Count - 1].Point;
    }

    private static (int Index, double Parameter) FindNearestAxis(
        IReadOnlyList<PlanSegment> axes,
        PlanPoint start,
        double ux,
        double uy,
        double minCos,
        double target,
        double zeroSegmentToleranceFt,
        int excludedIndex)
    {
        var bestIndex = -1;
        var bestParameter = 0.0;
        var bestDistance = double.PositiveInfinity;

        for (var index = 0; index < axes.Count; index++)
        {
            if (index == excludedIndex) continue;

            var axis = axes[index];
            var deltaX = axis.End.X - axis.Start.X;
            var deltaY = axis.End.Y - axis.Start.Y;
            var axisLength = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
            if (axisLength <= 1e-12) continue;

            var cross = ux * deltaY - uy * deltaX;
            if (Math.Abs(cross) <= 1e-12) continue;
            if (Math.Abs(ux * deltaX + uy * deltaY) / axisLength > minCos) continue;

            var parameter = ((axis.Start.X - start.X) * deltaY - (axis.Start.Y - start.Y) * deltaX) / cross;
            var distance = Math.Abs(parameter - target);
            if (distance <= zeroSegmentToleranceFt || distance >= bestDistance) continue;

            bestDistance = distance;
            bestIndex = index;
            bestParameter = parameter;
        }

        return (bestIndex, bestParameter);
    }

    private static void InsertAnchor(
        DimensionChainPlan plan,
        PlanPoint start,
        double ux,
        double uy,
        double parameter,
        int axisIndex)
    {
        var anchor = new PlanPoint(start.X + ux * parameter, start.Y + uy * parameter);

        var insertAt = plan.Points.Count;
        for (var index = 0; index < plan.Points.Count; index++)
        {
            var point = plan.Points[index].Point;
            if ((point.X - start.X) * ux + (point.Y - start.Y) * uy > parameter)
            {
                insertAt = index;
                break;
            }
        }

        plan.Points.Insert(insertAt, new DimensionChainPoint(anchor, anchor, -1, axisIndex));
    }

    private sealed class ChainState
    {
        private readonly double _directionX;
        private readonly double _directionY;
        private readonly double _originX;
        private readonly double _originY;
        private readonly int _firstSideIndex;
        private readonly List<int> _sideIndices = new();
        private readonly List<(PlanPoint Point, int JunctionIndex, double X)> _ticks = new();
        private double _maxY = double.NegativeInfinity;
        private PlanPoint _highestPoint;

        private ChainState(PlanPoint origin, PlanPoint direction, int firstSideIndex)
        {
            _originX = origin.X;
            _originY = origin.Y;
            _firstSideIndex = firstSideIndex;

            var length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
            if (length <= 1e-12)
            {
                _directionX = 1.0;
                _directionY = 0.0;
            }
            else
            {
                _directionX = direction.X / length;
                _directionY = direction.Y / length;
            }

            if (firstSideIndex >= 0) _sideIndices.Add(firstSideIndex);
        }

        public static ChainState Start(PlanPoint start, PlanPoint end, int sideIndex) =>
            new(start, new PlanPoint(end.X - start.X, end.Y - start.Y), sideIndex);

        public static ChainState StartAtPoint(PlanPoint origin, PlanSegment nextSide, int sideIndex) =>
            new(origin, new PlanPoint(nextSide.End.X - nextSide.Start.X, nextSide.End.Y - nextSide.Start.Y), sideIndex);

        public double ProjectX(PlanPoint point) =>
            (point.X - _originX) * _directionX + (point.Y - _originY) * _directionY;

        public double ProjectY(PlanPoint point) =>
            -(point.X - _originX) * _directionY + (point.Y - _originY) * _directionX;

        public bool ContinuesInDirection(PlanPoint start, PlanPoint end, double directionToleranceDeg)
        {
            var deltaX = end.X - start.X;
            var deltaY = end.Y - start.Y;
            var length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
            if (length <= 1e-12) return false;

            var cos = (deltaX * _directionX + deltaY * _directionY) / length;
            return cos >= Math.Cos(directionToleranceDeg * Math.PI / 180.0);
        }

        public void AddTick(PlanPoint point, int junctionIndex, double zeroSegmentToleranceFt)
        {
            var x = ProjectX(point);
            var y = ProjectY(point);

            if (y > _maxY)
            {
                _maxY = y;
                _highestPoint = point;
            }

            if (_ticks.Count > 0 && Math.Abs(_ticks[_ticks.Count - 1].X - x) < zeroSegmentToleranceFt)
                return;

            _ticks.Add((point, junctionIndex, x));
            if (junctionIndex >= 0) _sideIndices.Add(junctionIndex);
        }

        public DimensionChainPlan? Close(double chainOffsetFt, double zeroSegmentToleranceFt)
        {
            if (_ticks.Count < 2) return null;

            var lineY = _maxY + chainOffsetFt;

            var ordered = new List<(PlanPoint Point, int JunctionIndex, double X, int Insertion)>(_ticks.Count);
            for (var index = 0; index < _ticks.Count; index++)
                ordered.Add((_ticks[index].Point, _ticks[index].JunctionIndex, _ticks[index].X, index));

            ordered.Sort((first, second) =>
            {
                var byX = first.X.CompareTo(second.X);
                return byX != 0 ? byX : first.Insertion.CompareTo(second.Insertion);
            });

            var points = new List<DimensionChainPoint>(ordered.Count);
            var previousX = double.NaN;
            foreach (var tick in ordered)
            {
                if (points.Count > 0 && Math.Abs(tick.X - previousX) < zeroSegmentToleranceFt) continue;
                previousX = tick.X;
                points.Add(new DimensionChainPoint(
                    new PlanPoint(
                        _originX + _directionX * tick.X - _directionY * lineY,
                        _originY + _directionY * tick.X + _directionX * lineY),
                    tick.Point,
                    tick.JunctionIndex,
                    -1));
            }

            if (points.Count < 2) return null;

            var sideIndices = new List<int>();
            foreach (var sideIndex in _sideIndices)
            {
                if (sideIndex >= 0 && !sideIndices.Contains(sideIndex)) sideIndices.Add(sideIndex);
            }

            if (_firstSideIndex >= 0 && !sideIndices.Contains(_firstSideIndex))
                sideIndices.Add(_firstSideIndex);

            return new DimensionChainPlan(sideIndices, points, _highestPoint);
        }
    }
}
