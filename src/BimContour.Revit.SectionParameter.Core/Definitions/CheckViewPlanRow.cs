using System;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     One row of the check-view plan: a form that participates in the fill, the 3D view and its
///     view template derived from it, and the value the view's filter matches (the form name).
/// </summary>
public sealed class CheckViewPlanRow
{
    public CheckViewPlanRow(string key, string formName, string viewName, string templateName, string filterValue)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Form key is required", nameof(key))
            : key;
        FormName = formName ?? string.Empty;
        ViewName = viewName ?? string.Empty;
        TemplateName = templateName ?? string.Empty;
        FilterValue = filterValue ?? string.Empty;
    }

    public string Key { get; }

    public string FormName { get; }

    public string ViewName { get; }

    /// <summary>The view template derived from the view; it carries the view's form filter.</summary>
    public string TemplateName { get; }

    public string FilterValue { get; }
}
