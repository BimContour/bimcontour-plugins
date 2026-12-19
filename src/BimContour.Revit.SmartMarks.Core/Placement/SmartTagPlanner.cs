using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;
using BimContour.Revit.SmartMarks.Core.Results;

namespace BimContour.Revit.SmartMarks.Core.Placement;

/// <summary>
///     The collision-free tag placement engine. It works entirely on plan geometry: it scans a candidate
///     grid inside a room, rejects positions whose tag head leaves the room or touches a visible element
///     (or another tag), scores the remaining positions by wall clearance and distance to the room anchor,
///     and falls back to a neighbour room or to an outside position with a leader.
///     <para>
///     The engine is deterministic and free of Revit API types, so the whole placement policy is covered
///     by unit tests. The Revit layer only supplies room outlines, obstacle rectangles and tag sizes, then
///     applies the resulting positions.
///     </para>
/// </summary>
public sealed class SmartTagPlanner
{
    /// <summary>Plans a tag position for every room.</summary>
    public TagLayoutResult Plan(
        IReadOnlyList<RoomShape> rooms,
        IReadOnlyList<TagObstacle> obstacles,
        IReadOnlyList<PlanRect> existingTagRects,
        TagFootprint footprint,
        TagPlacementOptions options,
        PlanRect? viewBounds = null)
    {
        if (rooms is null) throw new ArgumentNullException(nameof(rooms));
        if (obstacles is null) throw new ArgumentNullException(nameof(obstacles));
        if (existingTagRects is null) throw new ArgumentNullException(nameof(existingTagRects));
        if (footprint is null) throw new ArgumentNullException(nameof(footprint));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var normalized = options.Normalize();
        var index = BuildObstacleIndex(obstacles, normalized);
        var occupied = new List<PlanRect>();
        var occupiedIndex = new PlanRectIndex(normalized.IndexCellMillimeters);
        if (normalized.AvoidExistingTags)
            foreach (var rect in existingTagRects)
            {
                var inflated = rect.Inflate(normalized.TagMarginMillimeters / 2.0);
                occupied.Add(inflated);
                occupiedIndex.Add(inflated);
            }

        var byKey = new Dictionary<string, TagPlacement>(StringComparer.Ordinal);
        var order = rooms
            .OrderBy(room => room.Area)
            .ThenBy(room => room.Key, StringComparer.Ordinal)
            .ToList();

        foreach (var room in order)
        {
            var placement = PlaceRoom(room, rooms, index, occupied, occupiedIndex, footprint, normalized, viewBounds);
            byKey[room.Key] = placement;
            if (placement.Kind != TagPlacementKind.Skipped)
            {
                var inflated = placement.Rect.Inflate(normalized.TagMarginMillimeters / 2.0);
                occupied.Add(inflated);
                occupiedIndex.Add(inflated);
            }
        }

        var ordered = rooms.Select(room => byKey[room.Key]).ToList();
        return TagPlacementReport.Create(ordered);
    }

    private static PlanRectIndex BuildObstacleIndex(IReadOnlyList<TagObstacle> obstacles, TagPlacementOptions options)
    {
        var index = new PlanRectIndex(options.IndexCellMillimeters);
        foreach (var obstacle in obstacles) index.Add(obstacle.Bounds.Inflate(options.ObstacleMarginMillimeters));
        return index;
    }

    private static TagPlacement PlaceRoom(
        RoomShape room,
        IReadOnlyList<RoomShape> allRooms,
        PlanRectIndex index,
        IReadOnlyList<PlanRect> occupied,
        PlanRectIndex occupiedIndex,
        TagFootprint footprint,
        TagPlacementOptions options,
        PlanRect? viewBounds)
    {
        var anchor = room.Anchor;

        if (options.Mode == TagPlacementMode.OutsideOnly)
        {
            var outsideOnly = TryOutside(room, index, occupied, occupiedIndex, footprint, options, viewBounds);
            return outsideOnly ?? BestEffort(room, index, occupied, occupiedIndex, footprint, options, anchor, null);
        }

        var inside = FindInside(room, index, occupied, occupiedIndex, footprint, options, anchor);
        if (inside is { IsFree: true }) return ToInside(room, inside.Value);

        if (options.Mode == TagPlacementMode.InsideOnly)
            return BestEffort(room, index, occupied, occupiedIndex, footprint, options, anchor, inside);

        var neighbor = options.AllowNeighborRoom
            ? TryNeighbor(room, allRooms, index, occupied, occupiedIndex, footprint, options)
            : null;

        var outside = options.AllowOutside
            ? TryOutside(room, index, occupied, occupiedIndex, footprint, options, viewBounds)
            : null;

        var chosen = ChooseFallback(neighbor, outside);
        if (chosen is not null) return chosen;

        return BestEffort(room, index, occupied, occupiedIndex, footprint, options, anchor, inside);
    }

    private static TagPlacement? ChooseFallback(TagPlacement? neighbor, TagPlacement? outside)
    {
        if (neighbor is null) return outside;
        if (outside is null) return neighbor;

        // Shortest visible leader wins: the user asked for no overlaps, but a tag that jumps across the
        // plan is worse than one just outside the room.
        var neighborLength = neighbor.Leader?.LengthMillimeters ?? double.MaxValue;
        var outsideLength = outside.Leader?.LengthMillimeters ?? double.MaxValue;
        return neighborLength <= outsideLength ? neighbor : outside;
    }

    private static TagPlacement ToInside(RoomShape room, Candidate candidate) =>
        new(room, TagPlacementKind.Inside, candidate.Head, candidate.Rect, candidate.Clearance,
            candidate.ObstacleCount, candidate.TagOverlapAreaMm2,
            note: candidate.Clearance > 0.0 ? string.Empty : "Марка у стены");

    private static TagPlacement BestEffort(
        RoomShape room,
        PlanRectIndex index,
        IReadOnlyList<PlanRect> occupied,
        PlanRectIndex occupiedIndex,
        TagFootprint footprint,
        TagPlacementOptions options,
        PlanPoint anchor,
        Candidate? fallback)
    {
        var candidate = fallback ?? FindInside(room, index, occupied, occupiedIndex, footprint, options, anchor);
        if (candidate is null)
        {
            var rect = footprint.At(anchor);
            return new TagPlacement(room, TagPlacementKind.Skipped, anchor, rect, 0.0, 0, 0.0,
                note: "Марка не вписывается в помещение");
        }

        var value = candidate.Value;
        if (value.IsFree) return ToInside(room, value);
        if (!options.AllowBestEffort)
        {
            return new TagPlacement(room, TagPlacementKind.Skipped, value.Head, value.Rect,
                value.Clearance, value.ObstacleCount, value.TagOverlapAreaMm2,
                note: "Свободного места нет");
        }

        var note = value.ObstacleCount > 0
            ? $"Осталось пересечений: {value.ObstacleCount}"
            : "Марка поставлена вплотную к препятствию";

        return new TagPlacement(room, TagPlacementKind.InsideWithOverlap, value.Head, value.Rect,
            value.Clearance, value.ObstacleCount, value.TagOverlapAreaMm2, note: note);
    }

    private static Candidate? FindInside(
        RoomShape room,
        PlanRectIndex index,
        IReadOnlyList<PlanRect> occupied,
        PlanRectIndex occupiedIndex,
        TagFootprint footprint,
        TagPlacementOptions options,
        PlanPoint anchor)
    {
        var bounds = room.Bounds;
        if (!bounds.IsValid) return null;

        var (countX, countY, stepX, stepY) = GridCounts(bounds, options);
        Candidate? bestFree = null;
        Candidate? bestFallback = null;

        var hits = new List<int>();
        var seen = new HashSet<int>();
        var tagHits = new List<int>();
        var tagSeen = new HashSet<int>();

        for (var ix = 0; ix < countX; ix++)
        {
            var x = bounds.MinX + stepX * (ix + 0.5);
            for (var iy = 0; iy < countY; iy++)
            {
                var y = bounds.MinY + stepY * (iy + 0.5);
                var head = new PlanPoint(x, y);
                var rect = footprint.At(head);
                if (!room.Contains(rect)) continue;

                hits.Clear();
                seen.Clear();
                index.Query(rect, hits, seen);
                var obstacleCount = hits.Count;
                var overlapArea = TagOverlapArea(
                    rect, occupied, occupiedIndex, options.TagMarginMillimeters, tagHits, tagSeen);
                var clearance = room.BoundaryDistance(rect);
                var free = obstacleCount == 0 && overlapArea <= 0.0;
                var distance = head.DistanceTo(anchor);
                var score = free
                    ? FreeScore(clearance, options.DesiredClearanceMillimeters, distance, options.GridStepMillimeters)
                    : BusyScore(obstacleCount, overlapArea, distance);

                var candidate = new Candidate(head, rect, clearance, obstacleCount, overlapArea, score, free);
                if (free)
                {
                    if (bestFree is null || IsBetter(candidate, bestFree.Value)) bestFree = candidate;
                }
                else if (bestFallback is null || IsBetter(candidate, bestFallback.Value))
                {
                    bestFallback = candidate;
                }
            }
        }

        return bestFree ?? bestFallback;
    }

    private static TagPlacement? TryNeighbor(
        RoomShape source,
        IReadOnlyList<RoomShape> rooms,
        PlanRectIndex index,
        IReadOnlyList<PlanRect> occupied,
        PlanRectIndex occupiedIndex,
        TagFootprint footprint,
        TagPlacementOptions options)
    {
        var neighborRooms = source.GroupKey is not null
            ? rooms.Where(room => !ReferenceEquals(room, source) &&
                                  string.Equals(room.GroupKey, source.GroupKey, StringComparison.Ordinal))
            : NearbyRooms(source, rooms, options.NeighborSearchRadiusMillimeters);

        TagPlacement? best = null;
        var checkedRooms = 0;
        foreach (var neighbor in neighborRooms)
        {
            if (checkedRooms >= options.MaxNeighborRooms) break;
            checkedRooms++;

            var candidate = FindInside(neighbor, index, occupied, occupiedIndex, footprint, options, source.Anchor);
            if (candidate is not { IsFree: true }) continue;

            var leader = LeaderPlanner.Plan(source, candidate.Value.Head, options);
            if (leader is null) continue;

            var placement = new TagPlacement(
                source,
                TagPlacementKind.NeighborLeader,
                candidate.Value.Head,
                candidate.Value.Rect,
                candidate.Value.Clearance,
                0,
                0.0,
                leader,
                neighbor.Key,
                $"Перенос в «{DisplayName(neighbor)}»");

            if (best is null || placement.Leader!.LengthMillimeters < best.Leader!.LengthMillimeters)
                best = placement;
        }

        return best;
    }

    private static IEnumerable<RoomShape> NearbyRooms(
        RoomShape source,
        IReadOnlyList<RoomShape> rooms,
        double radius)
    {
        var sourceBounds = source.Bounds;
        return rooms
            .Where(room => !ReferenceEquals(room, source))
            .Select(room => new { Room = room, Distance = sourceBounds.DistanceTo(room.Bounds) })
            .Where(pair => pair.Distance <= radius)
            .OrderBy(pair => pair.Distance)
            .ThenBy(pair => pair.Room.Key, StringComparer.Ordinal)
            .Select(pair => pair.Room);
    }

    private static TagPlacement? TryOutside(
        RoomShape room,
        PlanRectIndex index,
        IReadOnlyList<PlanRect> occupied,
        PlanRectIndex occupiedIndex,
        TagFootprint footprint,
        TagPlacementOptions options,
        PlanRect? viewBounds)
    {
        var bounds = room.Bounds;
        if (!bounds.IsValid) return null;

        var view = viewBounds ?? bounds.Inflate(10_000.0);
        var (direction, side) = NearestViewEdge(bounds, view);
        if (Math.Abs(direction.X) < 0.5 && Math.Abs(direction.Y) < 0.5) return null;

        var perpendiculars = PerpendicularPositions(bounds, footprint, direction);
        var bestHead = default(PlanPoint);
        var bestRect = default(PlanRect);
        var bestDistance = double.MaxValue;
        var found = false;

        var hits = new List<int>();
        var seen = new HashSet<int>();
        var tagHits = new List<int>();
        var tagSeen = new HashSet<int>();

        foreach (var perpendicular in perpendiculars)
        {
            for (var stepIndex = 0; stepIndex < options.MaxOutsideSteps; stepIndex++)
            {
                var offset = stepIndex * options.OutsideStepMillimeters;
                var head = BuildOutsideHead(bounds, footprint, perpendicular, direction,
                    options.OutsideOffsetMillimeters + offset);
                var rect = footprint.At(head);

                if (!IsInsideView(rect, view)) break;

                hits.Clear();
                seen.Clear();
                index.Query(rect, hits, seen);
                if (hits.Count > 0) continue;

                var overlap = TagOverlapArea(
                    rect, occupied, occupiedIndex, options.TagMarginMillimeters, tagHits, tagSeen);
                if (overlap > 0.0) continue;

                var distance = head.DistanceTo(room.Anchor);
                if (distance >= bestDistance) continue;

                bestHead = head;
                bestRect = rect;
                bestDistance = distance;
                found = true;
                break;
            }
        }

        if (!found) return null;

        var leader = LeaderPlanner.Plan(room, bestHead, options);
        var kind = leader is null ? TagPlacementKind.OutsideWithoutLeader : TagPlacementKind.OutsideLeader;
        var note = side switch
        {
            ViewSide.Left => "Снаружи, влево от помещения",
            ViewSide.Right => "Снаружи, вправо от помещения",
            ViewSide.Bottom => "Снаружи, вниз от помещения",
            ViewSide.Top => "Снаружи, вверх от помещения",
            _ => "Снаружи"
        };

        return new TagPlacement(room, kind, bestHead, bestRect, room.BoundaryDistance(bestRect), 0, 0.0,
            leader, note: note);
    }

    private static (PlanPoint Direction, ViewSide Side) NearestViewEdge(PlanRect room, PlanRect view)
    {
        var left = Math.Max(0.0, room.MinX - view.MinX);
        var right = Math.Max(0.0, view.MaxX - room.MaxX);
        var bottom = Math.Max(0.0, room.MinY - view.MinY);
        var top = Math.Max(0.0, view.MaxY - room.MaxY);
        var minimum = Math.Min(Math.Min(left, right), Math.Min(bottom, top));

        if (Math.Abs(minimum - left) < 1e-6) return (new PlanPoint(-1.0, 0.0), ViewSide.Left);
        if (Math.Abs(minimum - right) < 1e-6) return (new PlanPoint(1.0, 0.0), ViewSide.Right);
        if (Math.Abs(minimum - bottom) < 1e-6) return (new PlanPoint(0.0, -1.0), ViewSide.Bottom);
        return (new PlanPoint(0.0, 1.0), ViewSide.Top);
    }

    private static List<double> PerpendicularPositions(PlanRect bounds, TagFootprint footprint, PlanPoint direction)
    {
        var values = new List<double>();
        var alongY = Math.Abs(direction.X) > 0.5;
        var minimum = alongY ? bounds.MinY + footprint.Height / 2.0 : bounds.MinX + footprint.Width / 2.0;
        var maximum = alongY ? bounds.MaxY - footprint.Height / 2.0 : bounds.MaxX - footprint.Width / 2.0;
        if (maximum < minimum)
        {
            var middle = (minimum + maximum) / 2.0;
            values.Add(middle);
            return values;
        }

        const int positions = 7;
        for (var index = 0; index < positions; index++)
        {
            var t = positions == 1 ? 0.5 : index / (double)(positions - 1);
            values.Add(minimum + (maximum - minimum) * t);
        }

        // The room anchor is the most natural first choice; keep the order deterministic and try it first.
        var anchorValue = alongY ? bounds.Center.Y : bounds.Center.X;
        if (!values.Contains(anchorValue)) values.Insert(0, anchorValue);
        return values;
    }

    private static PlanPoint BuildOutsideHead(
        PlanRect bounds,
        TagFootprint footprint,
        double perpendicular,
        PlanPoint direction,
        double offset)
    {
        if (Math.Abs(direction.X) > 0.5)
        {
            var x = direction.X > 0.0
                ? bounds.MaxX + footprint.Width / 2.0 + offset
                : bounds.MinX - footprint.Width / 2.0 - offset;
            return new PlanPoint(x, perpendicular);
        }

        var y = direction.Y > 0.0
            ? bounds.MaxY + footprint.Height / 2.0 + offset
            : bounds.MinY - footprint.Height / 2.0 - offset;
        return new PlanPoint(perpendicular, y);
    }

    private static bool IsInsideView(PlanRect rect, PlanRect view) =>
        rect.MinX >= view.MinX - 1e-6 && rect.MaxX <= view.MaxX + 1e-6 &&
        rect.MinY >= view.MinY - 1e-6 && rect.MaxY <= view.MaxY + 1e-6;

    private static double TagOverlapArea(
        PlanRect rect,
        IReadOnlyList<PlanRect> occupied,
        PlanRectIndex occupiedIndex,
        double margin,
        List<int> hits,
        HashSet<int> seen)
    {
        if (occupied.Count == 0) return 0.0;

        var probe = rect.Inflate(margin / 2.0);
        hits.Clear();
        seen.Clear();
        occupiedIndex.Query(probe, hits, seen);

        var area = 0.0;
        foreach (var index in hits) area += probe.OverlapArea(occupied[index]);
        return area;
    }

    private static double FreeScore(double clearance, double desiredClearance, double distance, double step)
    {
        var shortfall = Math.Max(0.0, desiredClearance - clearance);
        var clearancePenalty = shortfall * 1_000.0;
        return clearancePenalty + distance + step / 100.0;
    }

    private static double BusyScore(int obstacleCount, double overlapArea, double distance) =>
        1_000_000_000.0 + obstacleCount * 1_000_000.0 + overlapArea * 100.0 + distance;

    private static bool IsBetter(Candidate candidate, Candidate current)
    {
        var epsilon = 1e-6;
        if (candidate.Score < current.Score - epsilon) return true;
        if (candidate.Score > current.Score + epsilon) return false;

        // Deterministic tie-break: bottom-left first, then right, so two runs on the same model agree.
        if (candidate.Head.Y < current.Head.Y - epsilon) return true;
        if (candidate.Head.Y > current.Head.Y + epsilon) return false;
        return candidate.Head.X < current.Head.X - epsilon;
    }

    private static (int CountX, int CountY, double StepX, double StepY) GridCounts(
        PlanRect bounds, TagPlacementOptions options)
    {
        var minSide = Math.Min(bounds.Width, bounds.Height);
        if (minSide <= 0.0) return (1, 1, bounds.Width, bounds.Height);

        var step = Math.Max(options.GridStepMillimeters, minSide / options.GridSubdivisions);
        var countX = Math.Max(1, (int)Math.Floor(bounds.Width / step));
        var countY = Math.Max(1, (int)Math.Floor(bounds.Height / step));

        if ((long)countX * countY > options.MaxCandidatesPerRoom)
        {
            var factor = Math.Sqrt((double)(countX * countY) / options.MaxCandidatesPerRoom);
            countX = Math.Max(1, (int)(countX / factor));
            countY = Math.Max(1, (int)(countY / factor));
        }

        return (countX, countY, bounds.Width / countX, bounds.Height / countY);
    }

    private static string DisplayName(RoomShape room) =>
        string.IsNullOrWhiteSpace(room.Number) ? room.Name : $"{room.Number} {room.Name}";

    private readonly struct Candidate
    {
        public Candidate(PlanPoint head, PlanRect rect, double clearance, int obstacleCount,
            double tagOverlapAreaMm2, double score, bool isFree)
        {
            Head = head;
            Rect = rect;
            Clearance = clearance;
            ObstacleCount = obstacleCount;
            TagOverlapAreaMm2 = tagOverlapAreaMm2;
            Score = score;
            IsFree = isFree;
        }

        public PlanPoint Head { get; }
        public PlanRect Rect { get; }
        public double Clearance { get; }
        public int ObstacleCount { get; }
        public double TagOverlapAreaMm2 { get; }
        public double Score { get; }
        public bool IsFree { get; }
    }

    private enum ViewSide
    {
        Left,
        Right,
        Bottom,
        Top
    }
}
