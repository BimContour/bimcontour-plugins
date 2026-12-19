using System;
using System.Collections.Generic;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Naming;

namespace BimContour.Revit.SectionParameter.Core.Planning;

/// <summary>
///     Builds the check-view plan: one 3D view per form that participates in the fill, in the form
///     table's order, each with its view template and the value its view filter matches.
/// </summary>
public static class CheckViewPlanBuilder
{
    /// <summary>
    ///     The check view's name derived from a form: the sanitized form name.
    /// </summary>
    public static string ViewNameFor(string formName) => RevitNameSanitizer.Sanitize(formName, "Форма");

    /// <summary>
    ///     The check view template's name derived from a form: «Шаблон &lt;имя&gt;».
    /// </summary>
    public static string TemplateNameFor(string viewName) => "Шаблон " + viewName;

    /// <summary>
    ///     Builds one row per included form with a name, preserving the table's order. Forms with an
    ///     empty name get no row — the view cannot be named after them. Different forms may sanitize
    ///     to the same name; later rows get a numeric suffix (« (2)», « (3)»), so a planned name
    ///     never collides with an earlier one, even when a form is literally named like an earlier
    ///     suffixed view.
    /// </summary>
    public static IReadOnlyList<CheckViewPlanRow> Build(IReadOnlyList<FormPlanRow> forms)
    {
        if (forms is null) throw new ArgumentNullException(nameof(forms));

        var rows = new List<CheckViewPlanRow>();
        var takenViewNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var takenTemplateNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var form in forms)
        {
            if (!form.IsIncluded) continue;
            if (string.IsNullOrWhiteSpace(form.Name)) continue;

            var viewName = UniqueName(ViewNameFor(form.Name), takenViewNames);
            rows.Add(new CheckViewPlanRow(
                form.Key,
                form.Name,
                viewName,
                UniqueName(TemplateNameFor(viewName), takenTemplateNames),
                form.Name));
        }

        return rows;
    }

    /// <summary>
    ///     Makes the base name unique against the names already taken: the first occurrence keeps the
    ///     name, later ones get « (2)», « (3)» and so on, skipping suffixes that are taken themselves.
    /// </summary>
    private static string UniqueName(string baseName, HashSet<string> takenNames)
    {
        var name = baseName;
        var index = 2;
        while (!takenNames.Add(name))
            name = $"{baseName} ({index++})";

        return name;
    }
}
