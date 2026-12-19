using System;
using System.Collections.Generic;
using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.Core.Planning;

/// <summary>
///     Merges the settings stored in a document with the document's current levels: every current
///     level gets one row in the current order; rows restore the stored participation flag and value
///     when the level was already configured; new levels start excluded with an empty value, so they
///     never trigger an unintended fill; levels that no longer exist are dropped.
/// </summary>
public static class LevelPlanBuilder
{
    /// <summary>
    ///     Builds the level table rows from the current levels and the stored settings.
    /// </summary>
    public static IReadOnlyList<LevelPlanRow> Build(IReadOnlyList<LevelIdentity> currentLevels, LevelParameterSettings? stored)
    {
        if (currentLevels is null) throw new ArgumentNullException(nameof(currentLevels));

        var storedByKey = new Dictionary<string, LevelAssignment>(StringComparer.Ordinal);
        if (stored is not null)
        {
            foreach (var assignment in stored.Assignments)
            {
                // The first assignment wins when a key is duplicated.
                if (!storedByKey.ContainsKey(assignment.Key))
                    storedByKey[assignment.Key] = assignment;
            }
        }

        var rows = new List<LevelPlanRow>(currentLevels.Count);
        foreach (var level in currentLevels)
        {
            rows.Add(storedByKey.TryGetValue(level.Key, out var assignment)
                ? new LevelPlanRow(level.Key, level.Name, assignment.IsIncluded, assignment.Value)
                : new LevelPlanRow(level.Key, level.Name, isIncluded: false, value: string.Empty));
        }

        return rows;
    }
}
