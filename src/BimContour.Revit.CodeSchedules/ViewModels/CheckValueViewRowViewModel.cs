using BimContour.Revit.CodeSchedules.Core.CheckViews;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     One row of the «Виды проверки по значениям» table: a planned value check view — a classifier
///     code with one paired parameter value — its selection flag and whether a view with that name
///     already exists in the document.
/// </summary>
public sealed partial class CheckValueViewRowViewModel : ObservableObject
{
    /// <summary>
    ///     Creates the row from a built spec.
    /// </summary>
    public CheckValueViewRowViewModel(CheckViewSpec spec, bool isSelected, bool hasView)
    {
        Spec = spec;
        _isSelected = isSelected;
        _hasView = hasView;
    }

    /// <summary>The planned value check view this row represents.</summary>
    public CheckViewSpec Spec { get; }

    /// <summary>The classifier code the view's filter matches.</summary>
    public string Code => Spec.Code;

    /// <summary>The paired parameter whose value the view additionally filters by.</summary>
    public string ParameterName => Spec.ValueFilter?.ParameterName ?? string.Empty;

    /// <summary>The paired parameter value the view isolates.</summary>
    public string Value => Spec.ValueFilter?.Value ?? string.Empty;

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
