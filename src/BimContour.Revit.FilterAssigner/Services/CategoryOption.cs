using System;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     One model category offered by the filter builder: the portable <c>BuiltInCategory</c> name
///     stored in the configuration plus the localized name shown to the user.
/// </summary>
public sealed class CategoryOption
{
    public CategoryOption(string builtInName, string displayName)
    {
        BuiltInName = string.IsNullOrWhiteSpace(builtInName)
            ? throw new ArgumentException("Built-in category name is required", nameof(builtInName))
            : builtInName;
        DisplayName = displayName ?? string.Empty;
    }

    /// <summary>The <c>BuiltInCategory</c> name, such as <c>OST_Walls</c>; the stable key.</summary>
    public string BuiltInName { get; }

    /// <summary>The localized category name shown in the UI.</summary>
    public string DisplayName { get; }
}
