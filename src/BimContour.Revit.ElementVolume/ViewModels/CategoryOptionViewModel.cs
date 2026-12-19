using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ElementVolume.ViewModels;

/// <summary>
///     One row of the category list in the settings: a model category with a checkbox that includes
///     it in the volume run. Only «Лестницы» is checked by default on the first open.
/// </summary>
public sealed partial class CategoryOptionViewModel : ObservableObject
{
    /// <summary>Creates the option.</summary>
    /// <param name="id">The category element id, used to persist the inclusion.</param>
    /// <param name="name">The localized category name.</param>
    /// <param name="isIncluded">Whether the category is checked.</param>
    public CategoryOptionViewModel(long id, string name, bool isIncluded)
    {
        Id = id;
        Name = name ?? string.Empty;
        _isIncluded = isIncluded;
    }

    /// <summary>The category's element id, used to persist the inclusion.</summary>
    public long Id { get; }

    /// <summary>The category's localized display name (read-only).</summary>
    public string Name { get; }

    /// <summary>Whether the category takes part in the run.</summary>
    [ObservableProperty] private bool _isIncluded;
}
