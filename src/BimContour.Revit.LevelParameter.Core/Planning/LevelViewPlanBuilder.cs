using System;
using System.Collections.Generic;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Naming;

namespace BimContour.Revit.LevelParameter.Core.Planning;

/// <summary>
///     Builds the plan of a level-view tab: one view per level that participates in the fill, in the
///     level table's order, named after the level.
/// </summary>
public static class LevelViewPlanBuilder
{
    /// <summary>
    ///     The view's name derived from a level: «План Этаж 1» or «3D Этаж 1». Characters Revit
    ///     prohibits in names are replaced with spaces.
    /// </summary>
    public static string ViewNameFor(LevelViewKind kind, string levelName) =>
        RevitNameSanitizer.Sanitize(
            (kind == LevelViewKind.FloorPlan ? "План " : "3D ") + (levelName ?? string.Empty),
            kind == LevelViewKind.FloorPlan ? "План" : "3D");

    /// <summary>
    ///     The name of the view's own copy of the user's template, used when the template controls the
    ///     view filters: «План Этаж 1 — шаблон».
    /// </summary>
    public static string TemplateCopyNameFor(string viewName) =>
        RevitNameSanitizer.Sanitize((viewName ?? string.Empty) + " — шаблон", "Шаблон вида");

    /// <summary>
    ///     Builds one row per included level, preserving the table's order.
    /// </summary>
    public static IReadOnlyList<LevelViewPlanRow> Build(IReadOnlyList<LevelPlanRow> levels, LevelViewKind kind)
    {
        if (levels is null) throw new ArgumentNullException(nameof(levels));

        var rows = new List<LevelViewPlanRow>();
        foreach (var level in levels)
        {
            if (level.IsIncluded)
                rows.Add(new LevelViewPlanRow(level.Key, level.Name, level.Value, ViewNameFor(kind, level.Name)));
        }

        return rows;
    }
}
