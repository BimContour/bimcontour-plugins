using System;
using System.Collections.Generic;
using BimContour.Revit.CodeSchedules.Core.Classification;
using BimContour.Revit.CodeSchedules.Core.Naming;

namespace BimContour.Revit.CodeSchedules.Core.Categories;

/// <summary>
///     Builds one <see cref="CategoryScheduleSpec" /> per unique Revit category of the classifier table.
///     Unlike the code schedules, a category schedule does not filter anything: it shows every
///     element of its category, with the parameter list the table marks with checkboxes for the
///     category's rows merged (union, first-appearance order).
/// </summary>
public sealed class CategoryScheduleSpecBuilder
{
    /// <summary>
    ///     Groups the table rows by their Revit category.
    /// </summary>
    /// <param name="table">The parsed classifier table.</param>
    /// <returns>The specs in first-appearance order of their categories.</returns>
    public IReadOnlyList<CategoryScheduleSpec> Build(ClassifierTable table)
    {
        if (table is null)
            throw new ArgumentNullException(nameof(table));

        var groups = new Dictionary<string, List<ClassifierRow>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in table.Rows)
        {
            if (!groups.TryGetValue(row.CategoryName, out var group))
            {
                group = new List<ClassifierRow>();
                groups.Add(row.CategoryName, group);
            }

            group.Add(row);
        }

        var takenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var specs = new List<CategoryScheduleSpec>(groups.Count);
        foreach (var group in groups.Values)
        {
            var categoryName = group[0].CategoryName;
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var fieldNames = new List<string>();
            var seenFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var row in group)
            {
                if (row.Code is not null) codes.Add(row.Code);

                foreach (var field in row.Fields)
                {
                    if (field.Checked) fieldNames.Add(field.Name);
                }
            }

            specs.Add(new CategoryScheduleSpec(
                UniqueName(RevitNameSanitizer.Sanitize(categoryName, "Категория"), takenNames),
                categoryName,
                group.Count,
                codes.Count,
                Distinct(fieldNames)));
        }

        return specs;
    }

    /// <summary>
    ///     Two table category names that differ only in characters Revit prohibits or in whitespace
    ///     sanitize to the same schedule name. Such names are unique within the batch, like the code
    ///     schedule names: the later one gets a numeric suffix.
    /// </summary>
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
            if (seen.Add(value)) result.Add(value);
        }

        return result;
    }
}
