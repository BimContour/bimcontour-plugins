using System;
using System.Collections.Generic;
using BimContour.Revit.CodeSchedules.Core.Naming;
using BimContour.Revit.CodeSchedules.Core.Schedules;

namespace BimContour.Revit.CodeSchedules.Core.CheckViews;

/// <summary>
///     Builds the check-view plan from the schedule specs: one row per spec with a classifier code,
///     in the table's order. Positions without a code have no code to filter a view by and are
///     skipped.
/// </summary>
public static class CheckViewSpecBuilder
{
    /// <summary>
    ///     The check view's name derived from a code and its description: «05.01.02 Форшахта»,
    ///     the same form the code's schedule carries. A position without a description keeps the
    ///     code alone.
    /// </summary>
    public static string ViewNameFor(string code, string description) =>
        RevitNameSanitizer.Sanitize(CodeAndDescription(code, description), "Вид");

    /// <summary>
    ///     The check view template's name derived from a code and its description:
    ///     «Шаблон 05.01.02 Форшахта», with the code alone when there is no description.
    /// </summary>
    public static string TemplateNameFor(string code, string description) =>
        RevitNameSanitizer.Sanitize("Шаблон " + CodeAndDescription(code, description), "Шаблон вида");

    /// <summary>
    ///     Builds one row per code spec, preserving the table's order. Two different codes may
    ///     sanitize to the same code-and-description name; the later row gets a numeric suffix, so
    ///     it does not collide with the earlier view forever.
    /// </summary>
    public static IReadOnlyList<CheckViewSpec> Build(IReadOnlyList<ScheduleSpec> specs)
    {
        if (specs is null) throw new ArgumentNullException(nameof(specs));

        var rows = new List<CheckViewSpec>(specs.Count);
        var takenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var takenViewNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var takenTemplateNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in specs)
        {
            var code = spec.Code ?? string.Empty;
            if (string.IsNullOrWhiteSpace(code) || !takenCodes.Add(code)) continue;

            rows.Add(new CheckViewSpec(
                code,
                code,
                spec.Description,
                spec.CategoryNames,
                UniqueName(ViewNameFor(code, spec.Description), takenViewNames),
                UniqueName(TemplateNameFor(code, spec.Description), takenTemplateNames)));
        }

        return rows;
    }

    /// <summary>
    ///     The name stem shared by the view and its template: «&lt;Код&gt; &lt;Описание&gt;», or
    ///     the code alone when the description is empty.
    /// </summary>
    private static string CodeAndDescription(string code, string description) =>
        string.IsNullOrWhiteSpace(description) ? code : code + " " + description;

    private static string UniqueName(string baseName, HashSet<string> takenNames)
    {
        var name = baseName;
        var index = 2;
        while (!takenNames.Add(name))
            name = $"{baseName} ({index++})";

        return name;
    }
}
