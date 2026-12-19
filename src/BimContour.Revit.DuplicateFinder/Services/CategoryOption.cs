namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     One model category offered by the check: the portable <c>BuiltInCategory</c> name stored in the
///     settings plus the localized name shown to the user and the flag of a recommended category.
/// </summary>
public sealed class CategoryOption
{
    /// <summary>Creates a category option.</summary>
    /// <param name="builtInName">The <c>BuiltInCategory</c> name, such as <c>OST_Walls</c>; the stable key.</param>
    /// <param name="displayName">The localized category name shown in the UI.</param>
    /// <param name="isRecommended">
    ///     Whether the category is recommended by default: a model category with material quantities,
    ///     so the quantity schedules count its elements.
    /// </param>
    public CategoryOption(string builtInName, string displayName, bool isRecommended)
    {
        BuiltInName = string.IsNullOrWhiteSpace(builtInName)
            ? throw new ArgumentException("Built-in category name is required", nameof(builtInName))
            : builtInName;
        DisplayName = displayName ?? string.Empty;
        IsRecommended = isRecommended;
    }

    /// <summary>The <c>BuiltInCategory</c> name, such as <c>OST_Walls</c>; the stable key.</summary>
    public string BuiltInName { get; }

    /// <summary>The localized category name shown in the UI.</summary>
    public string DisplayName { get; }

    /// <summary>
    ///     Whether the category is ticked by default: a model category with material quantities, so the
    ///     quantity schedules count its elements.
    /// </summary>
    public bool IsRecommended { get; }
}
