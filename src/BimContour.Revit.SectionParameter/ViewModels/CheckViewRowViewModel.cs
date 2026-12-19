using BimContour.Revit.SectionParameter.Core.Definitions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.SectionParameter.ViewModels;

/// <summary>
///     One row of the check-view table: a planned view, its selection flag and whether a view with
///     that name already exists in the document.
/// </summary>
public sealed partial class CheckViewRowViewModel : ObservableObject
{
    public CheckViewRowViewModel(CheckViewPlanRow plan, bool isSelected, bool hasView)
    {
        Plan = plan;
        _isSelected = isSelected;
        _hasView = hasView;
    }

    /// <summary>The planned view this row represents.</summary>
    public CheckViewPlanRow Plan { get; }

    /// <summary>The planned view's name.</summary>
    public string Name => Plan.ViewName;

    [ObservableProperty] private bool _isSelected;

    [ObservableProperty] private bool _hasView;

    /// <summary>The existence status shown in the table.</summary>
    public string StatusLabel => HasView ? "Есть" : "Нет";

    partial void OnHasViewChanged(bool value) => OnPropertyChanged(nameof(StatusLabel));
}
