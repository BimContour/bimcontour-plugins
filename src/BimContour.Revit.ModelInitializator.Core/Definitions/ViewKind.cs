namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     The kind of a view template. Mirrors the subset of <c>Autodesk.Revit.DB.ViewType</c>
///     that the initializer can recreate.
/// </summary>
public enum ViewKind
{
    FloorPlan,
    CeilingPlan,
    Section,
    Elevation,
    ThreeD,
    Legend,
    Drafting
}
