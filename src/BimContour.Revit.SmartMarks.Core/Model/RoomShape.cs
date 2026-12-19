using System;
using System.Collections.Generic;
using BimContour.Revit.SmartMarks.Core.Geometry;

namespace BimContour.Revit.SmartMarks.Core.Model;

/// <summary>
///     A room prepared for tag placement: its outline, the holes inside it (columns and shafts), the
///     anchor the tag should stay near and the optional apartment group used by neighbour relocation.
/// </summary>
public sealed class RoomShape
{
    private static readonly IReadOnlyList<PlanPolygon> NoHoles = Array.Empty<PlanPolygon>();

    /// <summary>Creates a room shape.</summary>
    public RoomShape(
        string key,
        long elementId,
        string number,
        string name,
        PlanPolygon outer,
        IReadOnlyList<PlanPolygon>? holes = null,
        PlanPoint? anchor = null,
        string? groupKey = null)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        ElementId = elementId;
        Number = number ?? string.Empty;
        Name = name ?? string.Empty;
        Outer = outer ?? throw new ArgumentNullException(nameof(outer));
        Holes = holes ?? NoHoles;
        Anchor = anchor ?? outer.Centroid;
        GroupKey = string.IsNullOrWhiteSpace(groupKey) ? null : groupKey;
    }

    /// <summary>The stable identity used by rows and the Revit layer.</summary>
    public string Key { get; }

    /// <summary>The Revit element id of the room.</summary>
    public long ElementId { get; }

    /// <summary>The room number.</summary>
    public string Number { get; }

    /// <summary>The room name.</summary>
    public string Name { get; }

    /// <summary>The outer outline.</summary>
    public PlanPolygon Outer { get; }

    /// <summary>Inner outlines (holes) inside the outer outline.</summary>
    public IReadOnlyList<PlanPolygon> Holes { get; }

    /// <summary>The point the tag prefers to stay near: the Revit location point or the outline centroid.</summary>
    public PlanPoint Anchor { get; }

    /// <summary>
    ///     The grouping key of the room: an apartment number for apartment rooms, otherwise null. Only
    ///     rooms with the same key are considered neighbours for the apartment path; rooms without a key
    ///     may use any nearby room.
    /// </summary>
    public string? GroupKey { get; }

    /// <summary>The outline bounds.</summary>
    public PlanRect Bounds => Outer.Bounds;

    /// <summary>The room area, mm², holes subtracted.</summary>
    public double Area
    {
        get
        {
            var area = Outer.Area;
            foreach (var hole in Holes) area -= hole.Area;
            return Math.Max(0.0, area);
        }
    }

    /// <summary>True when the rectangle lies completely inside the room and touches no hole.</summary>
    public bool Contains(PlanRect rect)
    {
        if (!Outer.Contains(rect)) return false;
        foreach (var hole in Holes)
            if (hole.Intersects(rect))
                return false;

        return true;
    }

    /// <summary>True when the point lies inside the room and outside every hole.</summary>
    public bool Contains(PlanPoint point)
    {
        if (!Outer.Contains(point)) return false;
        foreach (var hole in Holes)
            if (hole.Contains(point))
                return false;

        return true;
    }

    /// <summary>
    ///     The shortest distance from the rectangle to the room boundary (outer outline and holes);
    ///     zero when the rectangle touches or crosses the boundary.
    /// </summary>
    public double BoundaryDistance(PlanRect rect)
    {
        var minimum = Outer.DistanceTo(rect);
        foreach (var hole in Holes)
        {
            var distance = hole.DistanceTo(rect);
            if (distance < minimum) minimum = distance;
        }

        return minimum;
    }

    /// <summary>The nearest boundary hit of a ray, or false when the ray leaves the room without a hit.</summary>
    public bool TryRayHit(PlanPoint origin, PlanPoint direction, out PlanPoint hit, out double distance)
    {
        var found = Outer.TryRayHit(origin, direction, out hit, out distance);
        foreach (var hole in Holes)
        {
            if (!hole.TryRayHit(origin, direction, out var holeHit, out var holeDistance)) continue;
            if (found && holeDistance >= distance) continue;
            hit = holeHit;
            distance = holeDistance;
            found = true;
        }

        return found;
    }
}
