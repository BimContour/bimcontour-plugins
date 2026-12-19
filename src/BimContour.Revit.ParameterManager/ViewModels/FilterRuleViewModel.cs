using BimContour.Revit.ParameterManager.Core.Definitions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A row of the filter builder's rule list: a parameter, an operator and a comparison value.
/// </summary>
public sealed partial class FilterRuleViewModel : ObservableObject
{
    [ObservableProperty]
    private string _parameterName = string.Empty;

    [ObservableProperty]
    private ElementFilterOperator _operator = ElementFilterOperator.Contains;

    [ObservableProperty]
    private string _value = string.Empty;
}
