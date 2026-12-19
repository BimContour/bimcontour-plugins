using System;
using System.Collections.Generic;
using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.Core.Planning;

/// <summary>
///     Builds the check-view plan: one 3D view per level that participates in the fill, in the level
///     table's order, each with its view template and the value its view filter matches.
/// </summary>
public static class CheckViewPlanBuilder
{
    /// <summary>
    ///     The check view's name derived from a level: «3D — Этаж 1».
    /// </summary>
    public static string ViewNameFor(string levelName) => "3D — " + (levelName ?? string.Empty);

    /// <summary>
    ///     The check view template's name derived from a level: «3D — Этаж 1 — шаблон».
    /// </summary>
    public static string TemplateNameFor(string levelName) => ViewNameFor(levelName) + " — шаблон";

    /// <summary>
    ///     Builds one row per included level, preserving the table's order.
    /// </summary>
    public static IReadOnlyList<CheckViewPlanRow> Build(IReadOnlyList<LevelPlanRow> levels)
    {
        if (levels is null) throw new ArgumentNullException(nameof(levels));

        var rows = new List<CheckViewPlanRow>();
        foreach (var level in levels)
        {
            if (level.IsIncluded)
                rows.Add(new CheckViewPlanRow(level.Key, level.Name, ViewNameFor(level.Name), TemplateNameFor(level.Name), level.Value));
        }

        return rows;
    }
}
