using BimContour.Revit.CodeSchedules.Core.CheckViews;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     One row of the check-view table: a planned view, its selection flag and whether a view with
///     that name already exists in the document.
/// </summary>
public sealed partial class CheckViewRowViewModel : ObservableObject
{
    /// <summary>
    ///     Creates the row from a built spec.
    /// </summary>
    public CheckViewRowViewModel(CheckViewSpec spec, bool isSelected, bool hasView)
    {
        Spec = spec;
        _isSelected = isSelected;
        _hasView = hasView;
    }

    /// <summary>The planned view this row represents.</summary>
    public CheckViewSpec Spec { get; }

    /// <summary>The classifier code the view's filter matches.</summary>
    public string Code => Spec.Code;

    /// <summary>The planned view's name.</summary>
    public string Name => Spec.ViewName;

    /// <summary>The Revit categories the position spans.</summary>
    public string Categories => string.Join(", ", Spec.CategoryNames);

    /// <summary>The classifier description shown in the row tooltip.</summary>
    public string ToolTip => Spec.Description;

    [ObservableProperty] private bool _isSelected;

    [ObservableProperty] private bool _hasView;

    /// <summary>The reason behind the last outcome, shown in the status tooltip.</summary>
    [ObservableProperty] private string _statusDetail = string.Empty;

    /// <summary>The existence status shown in the table.</summary>
    public string StatusLabel => HasView ? "Есть" : "Нет";

    partial void OnHasViewChanged(bool value) => OnPropertyChanged(nameof(StatusLabel));
}
