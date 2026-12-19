using BimContour.Revit.Ui.Core.ElementFilter;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     A row of the filter builder's rule list: a parameter, an operator, the comparison value and
///     the numeric tolerance.
/// </summary>
public sealed partial class FilterRuleRowViewModel : ObservableObject
{
    public FilterRuleRowViewModel(FilterOperatorOption defaultOperator, string defaultTolerance)
    {
        _operator = defaultOperator;
        _tolerance = defaultTolerance;
    }

    [ObservableProperty] private string _parameterName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsValueRelevant))]
    private FilterOperatorOption _operator;

    [ObservableProperty] private string _value = string.Empty;

    [ObservableProperty] private string _tolerance;

    /// <summary>
    ///     Whether the operator compares a value: «Параметр существует» only checks that the
    ///     parameter is present, so its value and tolerance cells are disabled.
    /// </summary>
    public bool IsValueRelevant => Operator.Value != ParameterRuleOperator.Exists;
}
