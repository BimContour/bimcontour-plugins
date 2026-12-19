using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ElementLength.ViewModels;

/// <summary>
///     One row of the «Включаемые категории» list: a model category with a checkbox that includes
///     it in the grouping. Only «Каркас несущий» is included by default.
/// </summary>
public sealed partial class IncludedCategoryOptionViewModel : ObservableObject
{
    public IncludedCategoryOptionViewModel(long id, string name, bool isIncluded)
    {
        Id = id;
        Name = name;
        _isIncluded = isIncluded;
    }

    /// <summary>The category's element id, used to persist the inclusion.</summary>
    public long Id { get; }

    /// <summary>The category's display name (read-only).</summary>
    public string Name { get; }

    [ObservableProperty] private bool _isIncluded;
}
