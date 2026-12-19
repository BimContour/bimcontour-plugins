using System;
using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;

namespace BimContour.Revit.SmartMarks.Core.Placement;

/// <summary>
///     The planned position of one room tag: the tag anchor (<c>TagHeadPosition</c>), its visible head
///     rectangle, the free-space metrics and, when the tag is outside its room, the leader plan.
/// </summary>
public sealed class TagPlacement
{
    /// <summary>Creates a placement.</summary>
    public TagPlacement(
        RoomShape room,
        TagPlacementKind kind,
        PlanPoint head,
        PlanRect rect,
        double clearanceMillimeters,
        int obstacleCount,
        double tagOverlapAreaMm2,
        LeaderPlan? leader = null,
        string? neighborRoomKey = null,
        string note = "")
    {
        Room = room ?? throw new ArgumentNullException(nameof(room));
        Kind = kind;
        Head = head;
        Rect = rect;
        ClearanceMillimeters = clearanceMillimeters;
        ObstacleCount = obstacleCount;
        TagOverlapAreaMm2 = tagOverlapAreaMm2;
        Leader = leader;
        NeighborRoomKey = neighborRoomKey;
        Note = note ?? string.Empty;
    }

    /// <summary>The room the tag belongs to.</summary>
    public RoomShape Room { get; }

    /// <summary>Where the tag ended up.</summary>
    public TagPlacementKind Kind { get; }

    /// <summary>The tag anchor in the plan, mm.</summary>
    public PlanPoint Head { get; }

    /// <summary>The visible tag head rectangle in the plan, mm.</summary>
    public PlanRect Rect { get; }

    /// <summary>The gap between the head and the room boundary, mm.</summary>
    public double ClearanceMillimeters { get; }

    /// <summary>The number of visible elements the head still overlaps.</summary>
    public int ObstacleCount { get; }

    /// <summary>The area shared with already placed tags, mm².</summary>
    public double TagOverlapAreaMm2 { get; }

    /// <summary>The leader plan when the tag is outside its room; otherwise null.</summary>
    public LeaderPlan? Leader { get; }

    /// <summary>The room that received the tag when <see cref="Kind" /> is a neighbour placement.</summary>
    public string? NeighborRoomKey { get; }

    /// <summary>A short diagnostic note for the results table.</summary>
    public string Note { get; }

    /// <summary>The Revit tag id, filled by the Revit layer after the tag is created or moved.</summary>
    public long TagId { get; set; }

    /// <summary>True when the head does not overlap any element or placed tag.</summary>
    public bool IsCollisionFree => ObstacleCount == 0 && TagOverlapAreaMm2 <= 0.0 &&
                                   Kind != TagPlacementKind.InsideWithOverlap &&
                                   Kind != TagPlacementKind.Skipped;

    /// <summary>True when the placement is inside the source room.</summary>
    public bool IsInsideSourceRoom => Kind == TagPlacementKind.Inside ||
                                      Kind == TagPlacementKind.InsideWithOverlap;

    /// <summary>True when the placement has a problem worth flagging in the run summary.</summary>
    public bool HasProblem => Kind is TagPlacementKind.InsideWithOverlap or TagPlacementKind.Skipped;
}
