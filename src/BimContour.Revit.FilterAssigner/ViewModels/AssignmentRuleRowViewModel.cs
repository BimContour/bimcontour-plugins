using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     A row of the assignment rule list: the target parameter, the constant value written to it and
///     whether the value goes to the instance or to the type.
/// </summary>
public sealed partial class AssignmentRuleRowViewModel : ObservableObject
{
    public AssignmentRuleRowViewModel(TargetKindOption defaultTargetKind)
    {
        _targetKind = defaultTargetKind;
    }

    [ObservableProperty] private string _targetParameterName = string.Empty;

    [ObservableProperty] private string _constantValue = string.Empty;

    [ObservableProperty] private TargetKindOption _targetKind;
}
