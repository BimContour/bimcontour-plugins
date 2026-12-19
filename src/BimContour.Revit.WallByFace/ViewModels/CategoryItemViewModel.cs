using BimContour.Revit.WallByFace.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>One model category of the filter: the checkbox state and the portable settings key.</summary>
public sealed partial class CategoryItemViewModel : ObservableObject
{
    /// <summary>Creates the item.</summary>
    public CategoryItemViewModel(CategoryOption option, bool isSelected)
    {
        Key = option.Key;
        DisplayName = option.DisplayName;
        _isSelected = isSelected;
    }

    /// <summary>The portable <c>BuiltInCategory</c> name persisted in the settings.</summary>
    public string Key { get; }

    /// <summary>The localized category name.</summary>
    public string DisplayName { get; }

    /// <summary>Whether the category takes part in the filter.</summary>
    [ObservableProperty]
    private bool _isSelected;
}
