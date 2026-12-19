namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     One checkable model category in the category picker: the <c>BuiltInCategory</c> name the
///     position stores and the localized display name the user sees.
/// </summary>
public sealed partial class CategoryOptionViewModel : ObservableObject
{
    /// <summary>
    ///     Creates an option. <paramref name="isSelected" /> pre-checks the box for categories the
    ///     position already allows.
    /// </summary>
    public CategoryOptionViewModel(string bicName, string displayName, bool isSelected = false)
    {
        BicName = bicName ?? throw new ArgumentNullException(nameof(bicName));
        DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
        _isSelected = isSelected;
    }

    /// <summary>The <c>BuiltInCategory</c> enum name, e.g. <c>OST_Walls</c>; persisted in the position.</summary>
    public string BicName { get; }

    /// <summary>The localized category name shown to the user.</summary>
    public string DisplayName { get; }

    /// <summary>Whether the user checked the category.</summary>
    [ObservableProperty] private bool _isSelected;
}
