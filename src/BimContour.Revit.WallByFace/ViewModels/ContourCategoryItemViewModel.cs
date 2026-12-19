using System;
using BimContour.Revit.WallByFace.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     One model category of the «Контур стен» filter: the checkbox state and the portable settings
///     key.
/// </summary>
public sealed partial class ContourCategoryItemViewModel : ObservableObject
{
    /// <summary>Creates the item.</summary>
    /// <param name="option">The category the item stands for.</param>
    /// <param name="isSelected">Whether the category takes part in the filter at first.</param>
    public ContourCategoryItemViewModel(CategoryOption option, bool isSelected)
    {
        Key = option.Key;
        DisplayName = option.DisplayName;
        _isSelected = isSelected;
    }

    /// <summary>
    ///     Raised when the user ticks or clears the category. The parameter suggestions of the rule
    ///     table depend on the selected categories, so the tab refreshes them on the event.
    /// </summary>
    public event Action? SelectionChanged;

    /// <summary>The portable <c>BuiltInCategory</c> name persisted in the settings.</summary>
    public string Key { get; }

    /// <summary>The localized category name.</summary>
    public string DisplayName { get; }

    /// <summary>Whether the category takes part in the filter.</summary>
    [ObservableProperty] private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke();
}
