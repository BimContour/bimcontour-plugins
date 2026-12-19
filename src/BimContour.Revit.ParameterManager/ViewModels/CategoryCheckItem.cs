using BimContour.Revit.ParameterManager.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A model category in the filter builder's category checklist.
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

    [ObservableProperty]
    private bool _isSelected;
}
