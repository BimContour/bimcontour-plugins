using BimContour.Revit.LevelParameter.Core.Definitions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     One row of a «Планы»/«3D» table: a planned level view, its selection flag and whether a view
///     with that name already exists in the document.
/// </summary>
public sealed partial class LevelViewRowViewModel : ObservableObject
{
    public LevelViewRowViewModel(LevelViewPlanRow plan, bool isSelected, bool hasView)
    {
        Plan = plan;
        _isSelected = isSelected;
        _hasView = hasView;
    }

    /// <summary>The planned view this row represents.</summary>
    public LevelViewPlanRow Plan { get; }

    /// <summary>The planned view's name.</summary>
    public string Name => Plan.ViewName;

    [ObservableProperty] private bool _isSelected;

    [ObservableProperty] private bool _hasView;

    /// <summary>The existence status shown in the table.</summary>
    public string StatusLabel => HasView ? "Есть" : "Нет";

    partial void OnHasViewChanged(bool value) => OnPropertyChanged(nameof(StatusLabel));
}
