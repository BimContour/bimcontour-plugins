using BimContour.Revit.DuplicateFinder.Services;

namespace BimContour.Revit.DuplicateFinder.ViewModels;

/// <summary>
///     A model category in the category picker: the portable <c>BuiltInCategory</c> name stored in the
///     settings, the localized name shown to the user and the recommended flag.
/// </summary>
public sealed partial class CategoryCheckItem : ObservableObject
{
    /// <summary>Creates the picker item from a catalog entry.</summary>
    /// <param name="option">The catalog entry this item represents.</param>
    public CategoryCheckItem(CategoryOption option)
    {
        BuiltInName = option.BuiltInName;
        DisplayName = option.DisplayName;
        IsRecommended = option.IsRecommended;
    }

    /// <summary>The <c>BuiltInCategory</c> name, such as <c>OST_Walls</c>; the persisted key.</summary>
    public string BuiltInName { get; }

    /// <summary>The localized category name shown in the dialog.</summary>
    public string DisplayName { get; }

    /// <summary>Whether the category is ticked by default on the first run.</summary>
    public bool IsRecommended { get; }

    /// <summary>Whether the user ticked the category.</summary>
    [ObservableProperty] private bool _isSelected;
}
