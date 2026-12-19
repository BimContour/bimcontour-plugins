using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     The data that fully describes a view template: kind, category, level, view template,
///     filters and category visibility.
/// </summary>
public sealed class ViewDefinition : TemplateDefinition
{
    /// <summary>
    ///     Creates the definition. Fails fast on an empty name. Null collections are treated as empty.
    /// </summary>
    public ViewDefinition(
        string name,
        ViewKind kind,
        string category,
        string level,
        string viewTemplate,
        int scale,
        string discipline,
        IReadOnlyList<ViewFilter> filters,
        IReadOnlyList<CategoryVisibility> categoryVisibility)
        : base(name)
    {
        Kind = kind;
        Category = category ?? string.Empty;
        Level = level ?? string.Empty;
        ViewTemplate = viewTemplate ?? string.Empty;
        Scale = scale;
        Discipline = discipline ?? string.Empty;
        Filters = filters is null ? Array.Empty<ViewFilter>() : new List<ViewFilter>(filters);
        CategoryVisibility = categoryVisibility is null
            ? Array.Empty<CategoryVisibility>()
            : new List<CategoryVisibility>(categoryVisibility);
    }

    public ViewKind Kind { get; }

    public string Category { get; }

    public string Level { get; }

    public string ViewTemplate { get; }

    public int Scale { get; }

    public string Discipline { get; }

    public IReadOnlyList<ViewFilter> Filters { get; }

    public IReadOnlyList<CategoryVisibility> CategoryVisibility { get; }
}
