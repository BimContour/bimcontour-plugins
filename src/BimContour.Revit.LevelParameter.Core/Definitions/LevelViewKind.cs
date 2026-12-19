namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     The kind of level views a tab creates: floor plans or isometric 3D views.
/// </summary>
public enum LevelViewKind
{
    /// <summary>A floor plan created on the level itself.</summary>
    FloorPlan,

    /// <summary>An isometric 3D view, not tied to a level.</summary>
    ThreeD
}
