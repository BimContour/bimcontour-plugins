using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Finds the views an overwrite load would collide with, scoped to the reference kind: schedules
///     never clash with views, view templates never replace sheets, and sheets are never deleted.
/// </summary>
public static class ExistingViewFinder
{
    /// <summary>
    ///     The ids of the views bearing the given name (case-insensitive) that a reference of the
    ///     given kind may replace.
    /// </summary>
    public static ICollection<ElementId> Find(Document document, string name, CoreDefs.TemplateKind kind)
    {
        return document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .Where(view => string.Equals(view.Name, name, StringComparison.OrdinalIgnoreCase))
            .Where(view => IsReplaceable(kind, view))
            .Select(view => view.Id)
            .ToList();
    }

    private static bool IsReplaceable(CoreDefs.TemplateKind kind, View view)
    {
        if (kind == CoreDefs.TemplateKind.Schedule)
            return view is ViewSchedule { IsTitleblockRevisionSchedule: false };

        return view.IsTemplate || (view is not ViewSchedule && view is not ViewSheet);
    }
}
