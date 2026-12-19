using System;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     One row of the «Планы»/«3D» tabs: a level that participates in the fill, the view planned for
///     it and the value the isolation filter matches.
/// </summary>
public sealed class LevelViewPlanRow : IViewPlanRow
{
    public LevelViewPlanRow(string key, string levelName, string filterValue, string viewName)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Level key is required", nameof(key))
            : key;
        LevelName = levelName ?? string.Empty;
        FilterValue = filterValue ?? string.Empty;
        ViewName = viewName ?? string.Empty;
    }

    public string Key { get; }

    public string LevelName { get; }

    /// <summary>The value the view's isolation filter matches.</summary>
    public string FilterValue { get; }

    public string ViewName { get; }
}
