namespace BimContour.Revit.SmartMarks.Core.Placement;

/// <summary>
///     How the planner may move a tag out of its room when no free spot is found inside.
/// </summary>
public enum TagPlacementMode
{
    /// <summary>Prefer a spot inside the room; fall back to a neighbour or outside with a leader.</summary>
    Auto,

    /// <summary>Only place the tag inside its own room; report the room when no free spot exists.</summary>
    InsideOnly,

    /// <summary>Place the tag outside the room at the nearest view edge and add a leader.</summary>
    OutsideOnly
}

/// <summary>Where a tag ended up after planning.</summary>
public enum TagPlacementKind
{
    /// <summary>A free spot inside the room.</summary>
    Inside,

    /// <summary>A free spot in another room of the same group, with a leader to the source room.</summary>
    NeighborLeader,

    /// <summary>A free spot outside the room at the nearest view edge, with a leader.</summary>
    OutsideLeader,

    /// <summary>Outside the room, but no leader end could be computed.</summary>
    OutsideWithoutLeader,

    /// <summary>No free spot: the least bad inside position, with residual overlaps.</summary>
    InsideWithOverlap,

    /// <summary>No candidate at all; the tag was left untouched.</summary>
    Skipped
}

/// <summary>
///     Tunables of the smart tag placement. Distances are millimetres, matching the plugin settings and
///     the core geometry; the Revit layer converts to feet at the API boundary.
/// </summary>
public sealed class TagPlacementOptions
{
    /// <summary>The placement mode.</summary>
    public TagPlacementMode Mode { get; set; } = TagPlacementMode.Auto;

    /// <summary>
    ///     The preferred gap between a tag head and a wall. Positions that reach it score better; when
    ///     the room is too narrow the planner takes the largest available gap instead.
    /// </summary>
    public double DesiredClearanceMillimeters { get; set; } = 100.0;

    /// <summary>The obstacle rectangles are expanded by this margin before the collision test.</summary>
    public double ObstacleMarginMillimeters { get; set; } = 50.0;

    /// <summary>The minimum gap between two tag heads.</summary>
    public double TagMarginMillimeters { get; set; } = 100.0;

    /// <summary>The minimum candidate grid step. Smaller values find tighter spots but cost more time.</summary>
    public double GridStepMillimeters { get; set; } = 50.0;

    /// <summary>The grid is at most this many cells along the shorter room side.</summary>
    public int GridSubdivisions { get; set; } = 48;

    /// <summary>A safety cap on candidate nodes per room.</summary>
    public int MaxCandidatesPerRoom { get; set; } = 8_000;

    /// <summary>How far the leader end is pulled inside the room from the wall.</summary>
    public double LeaderInsetMillimeters { get; set; } = 50.0;

    /// <summary>The initial distance from the room bounding box to an outside tag head.</summary>
    public double OutsideOffsetMillimeters { get; set; } = 300.0;

    /// <summary>The step used to push an outside tag away until it is clear of obstacles.</summary>
    public double OutsideStepMillimeters { get; set; } = 50.0;

    /// <summary>The maximum number of push steps for an outside tag.</summary>
    public int MaxOutsideSteps { get; set; } = 80;

    /// <summary>Try a free spot in a neighbouring room when the source room has none.</summary>
    public bool AllowNeighborRoom { get; set; } = true;

    /// <summary>Try an outside position with a leader when no inside position is free.</summary>
    public bool AllowOutside { get; set; } = true;

    /// <summary>Consider tags already on the view as obstacles.</summary>
    public bool AvoidExistingTags { get; set; } = true;

    /// <summary>Fall back to the least bad inside position when every other path failed.</summary>
    public bool AllowBestEffort { get; set; } = true;

    /// <summary>The maximum number of neighbour rooms probed for a free spot.</summary>
    public int MaxNeighborRooms { get; set; } = 8;

    /// <summary>How far from the source room a neighbour is still considered, mm.</summary>
    public double NeighborSearchRadiusMillimeters { get; set; } = 6_000.0;

    /// <summary>The obstacle index cell size, mm.</summary>
    public double IndexCellMillimeters { get; set; } = 2_000.0;

    /// <summary>Returns a defensive copy with all values clamped to sane ranges.</summary>
    public TagPlacementOptions Normalize()
    {
        return new TagPlacementOptions
        {
            Mode = Mode,
            DesiredClearanceMillimeters = Clamp(DesiredClearanceMillimeters, 0.0, 5_000.0),
            ObstacleMarginMillimeters = Clamp(ObstacleMarginMillimeters, 0.0, 2_000.0),
            TagMarginMillimeters = Clamp(TagMarginMillimeters, 0.0, 2_000.0),
            GridStepMillimeters = Clamp(GridStepMillimeters, 5.0, 1_000.0),
            GridSubdivisions = System.Math.Max(4, GridSubdivisions),
            MaxCandidatesPerRoom = System.Math.Max(50, MaxCandidatesPerRoom),
            LeaderInsetMillimeters = Clamp(LeaderInsetMillimeters, 1.0, 1_000.0),
            OutsideOffsetMillimeters = Clamp(OutsideOffsetMillimeters, 0.0, 5_000.0),
            OutsideStepMillimeters = Clamp(OutsideStepMillimeters, 5.0, 500.0),
            MaxOutsideSteps = System.Math.Max(1, MaxOutsideSteps),
            AllowNeighborRoom = AllowNeighborRoom,
            AllowOutside = AllowOutside,
            AvoidExistingTags = AvoidExistingTags,
            AllowBestEffort = AllowBestEffort,
            MaxNeighborRooms = System.Math.Max(1, MaxNeighborRooms),
            NeighborSearchRadiusMillimeters = Clamp(NeighborSearchRadiusMillimeters, 500.0, 100_000.0),
            IndexCellMillimeters = Clamp(IndexCellMillimeters, 200.0, 20_000.0)
        };
    }

    private static double Clamp(double value, double minimum, double maximum) =>
        value < minimum ? minimum : (value > maximum ? maximum : value);
}
