namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     Where the plugin takes the elements to fill: every element in the project or only the ones
///     visible in the active view.
/// </summary>
public enum LevelScope
{
    /// <summary>Every element in the project.</summary>
    AllInProject,

    /// <summary>Elements visible in the active view.</summary>
    ActiveView
}
