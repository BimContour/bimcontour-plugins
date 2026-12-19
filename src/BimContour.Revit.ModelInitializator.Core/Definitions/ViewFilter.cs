using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     A view filter referenced by name. The filter must already exist in the target model.
/// </summary>
public sealed class ViewFilter
{
    /// <summary>
    ///     Creates the filter. Fails fast on an empty name.
    /// </summary>
    public ViewFilter(string name)
    {
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("View filter name is required", nameof(name))
            : name;
    }

    public string Name { get; }
}
