using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.CodeSchedules.Core.Classification;

namespace BimContour.Revit.CodeSchedules.Core.Schedules;

/// <summary>
///     Builds one <see cref="ScheduleSpec" /> per unique classifier code from the classifier table rows.
///     The rows of a code are merged: their Revit categories and checked parameters become the
///     schedule's category filter and fields (union, first-appearance order). Rows without a text
///     code are grouped by their category instead — the rooms block of the table stores a checkbox
///     in the code cell.
/// </summary>
public sealed class ScheduleSpecBuilder
{
    private const string NoCodeGroupPrefix = "«категория» ";

    /// <summary>
    ///     Groups the table rows into schedule specs, one per unique code.
    /// </summary>
    /// <param name="table">The parsed classifier table.</param>
    /// <returns>The specs in first-appearance order of their codes.</returns>
    public IReadOnlyList<ScheduleSpec> Build(ClassifierTable table)
    {
        if (table is null)
            throw new ArgumentNullException(nameof(table));

        var groups = GroupRows(table.Rows);
        var takenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var specs = new List<ScheduleSpec>(groups.Count);

        foreach (var group in groups.Values)
        {
            var warnings = new List<string>();
            var descriptions = group
                .Select(row => row.Description)
                .Where(description => description.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (descriptions.Count > 1)
                warnings.Add($"Описания строк кода различаются: {string.Join(" / ", descriptions)}.");

            // The rooms block has no classifier description: the cost item («Помещения») names
            // the schedule instead of the generic fallback.
            var description = descriptions.FirstOrDefault()
                ?? group.Select(row => row.CostItem).FirstOrDefault(costItem => costItem.Length > 0)
                ?? string.Empty;
            var name = UniqueName(ScheduleNamer.Build(group[0].Code, description), takenNames);

            specs.Add(new ScheduleSpec(
                name,
                group[0].Code,
                description,
                Distinct(group.Select(row => row.CategoryName)),
                Distinct(group.SelectMany(row => row.Fields)
                    .Where(field => field.Checked)
                    .Select(field => field.Name)),
                warnings));
        }

        return specs;
    }

    private static Dictionary<string, List<ClassifierRow>> GroupRows(IReadOnlyList<ClassifierRow> rows)
    {
        var groups = new Dictionary<string, List<ClassifierRow>>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var key = row.Code ?? NoCodeGroupPrefix + row.CategoryName;
            if (!groups.TryGetValue(key, out var group))
            {
                group = new List<ClassifierRow>();
                groups.Add(key, group);
            }

            group.Add(row);
        }

        return groups;
    }

    private static string UniqueName(string baseName, HashSet<string> takenNames)
    {
        var name = baseName;
        var index = 2;
        while (!takenNames.Add(name))
            name = $"{baseName} ({index++})";

        return name;
    }

    private static IReadOnlyList<string> Distinct(IEnumerable<string> values)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value) || !seen.Add(value.Trim()))
                continue;

            result.Add(value.Trim());
        }

        return result;
    }
}
