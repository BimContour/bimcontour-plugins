using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     One row of the «Кроме категорий» list: a model category with a checkbox that excludes it from
///     the validation.
/// </summary>
public sealed partial class CategoryOptionViewModel : ObservableObject
{
    public CategoryOptionViewModel(long id, string name, bool isExcluded)
    {
        Id = id;
        Name = name;
        _isExcluded = isExcluded;
    }

    /// <summary>The category's element id, used to persist the exclusion.</summary>
    public long Id { get; }

    /// <summary>The category's display name (read-only).</summary>
    public string Name { get; }

    [ObservableProperty] private bool _isExcluded;
}
