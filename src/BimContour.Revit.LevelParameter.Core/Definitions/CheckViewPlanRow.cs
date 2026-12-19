using System;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     One row of the check-view plan: a level that participates in the fill, the check view and its
///     view template derived from it, and the value the view's filter matches.
/// </summary>
public sealed class CheckViewPlanRow : IViewPlanRow
{
    public CheckViewPlanRow(string key, string levelName, string viewName, string templateName, string filterValue)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Level key is required", nameof(key))
            : key;
        LevelName = levelName ?? string.Empty;
        ViewName = viewName ?? string.Empty;
        TemplateName = templateName ?? string.Empty;
        FilterValue = filterValue ?? string.Empty;
    }

    public string Key { get; }

    public string LevelName { get; }

    public string ViewName { get; }

    /// <summary>The view template derived from the view; it carries the view's level filter.</summary>
    public string TemplateName { get; }

    public string FilterValue { get; }
}
