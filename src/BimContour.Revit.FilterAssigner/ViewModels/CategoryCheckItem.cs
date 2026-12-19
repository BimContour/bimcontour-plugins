using BimContour.Revit.FilterAssigner.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     A model category in the category picker: the portable <c>BuiltInCategory</c> name stored in
///     the configuration plus the localized name shown to the user.
/// </summary>
public sealed partial class CategoryCheckItem : ObservableObject
{
    public CategoryCheckItem(CategoryOption option)
    {
        BuiltInName = option.BuiltInName;
        DisplayName = option.DisplayName;
    }

    public string BuiltInName { get; }

    public string DisplayName { get; }

    [ObservableProperty] private bool _isSelected;
}
