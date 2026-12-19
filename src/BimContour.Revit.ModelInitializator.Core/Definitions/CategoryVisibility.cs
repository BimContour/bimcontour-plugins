using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     The visibility state of a single model category in a view template.
/// </summary>
public sealed class CategoryVisibility
{
    /// <summary>
    ///     Creates the entry. Fails fast on an empty category.
    /// </summary>
    public CategoryVisibility(string category, bool hidden)
    {
        Category = string.IsNullOrWhiteSpace(category)
            ? throw new ArgumentException("Category is required", nameof(category))
            : category;
        Hidden = hidden;
    }

    public string Category { get; }

    public bool Hidden { get; }
}
