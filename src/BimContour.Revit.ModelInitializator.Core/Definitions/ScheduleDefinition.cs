using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     The data that fully describes a schedule template: category, fields, filters, sorting and view template.
/// </summary>
public sealed class ScheduleDefinition : TemplateDefinition
{
    /// <summary>
    ///     Creates the definition. Fails fast on an empty name or category. Null collections are treated as empty.
    /// </summary>
    public ScheduleDefinition(
        string name,
        string category,
        string viewTemplate,
        IReadOnlyList<ScheduleField> fields,
        IReadOnlyList<ScheduleFilter> filters,
        IReadOnlyList<SortGroupField> sortGroup)
        : base(name)
    {
        Category = string.IsNullOrWhiteSpace(category)
            ? throw new ArgumentException("Category is required", nameof(category))
            : category;
        ViewTemplate = viewTemplate ?? string.Empty;
        Fields = Copy(fields);
        Filters = Copy(filters);
        SortGroup = Copy(sortGroup);
    }

    public string Category { get; }

    public string ViewTemplate { get; }

    public IReadOnlyList<ScheduleField> Fields { get; }

    public IReadOnlyList<ScheduleFilter> Filters { get; }

    public IReadOnlyList<SortGroupField> SortGroup { get; }

    private static IReadOnlyList<T> Copy<T>(IReadOnlyList<T>? source)
    {
        return source is null ? Array.Empty<T>() : new List<T>(source);
    }
}
