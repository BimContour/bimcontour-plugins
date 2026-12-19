using System;
using System.Collections.Generic;
using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.Core.Planning;

/// <summary>
///     Merges the settings stored in a document with the document's current forms: every current
///     form gets one row in the current order, with the name read from the document — a form renamed
///     in Revit is reflected immediately — and the stored participation flag when the form was
///     already configured. New forms start excluded, so they never trigger an unintended fill; forms
///     that no longer exist are dropped.
/// </summary>
public static class FormPlanBuilder
{
    /// <summary>
    ///     Builds the form table rows from the current forms and the stored settings.
    /// </summary>
    public static IReadOnlyList<FormPlanRow> Build(IReadOnlyList<FormIdentity> currentForms, SectionParameterSettings? stored)
    {
        if (currentForms is null) throw new ArgumentNullException(nameof(currentForms));

        var storedByKey = new Dictionary<string, FormAssignment>(StringComparer.Ordinal);
        if (stored is not null)
        {
            foreach (var assignment in stored.FormAssignments)
            {
                // The first assignment wins when a key is duplicated.
                if (!storedByKey.ContainsKey(assignment.Key))
                    storedByKey[assignment.Key] = assignment;
            }
        }

        var rows = new List<FormPlanRow>(currentForms.Count);
        foreach (var form in currentForms)
        {
            // The name always comes from the document: the form's Revit name is what the fill
            // writes, so the stored flag alone is restored.
            var isIncluded = storedByKey.TryGetValue(form.Key, out var assignment) && assignment.IsIncluded;
            rows.Add(new FormPlanRow(form.Key, form.Name, isIncluded));
        }

        return rows;
    }
}
