using System.Collections.Generic;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>A display label paired with a <see cref="ParameterRuleOperator" />.</summary>
public sealed class FilterOperatorOption
{
    public FilterOperatorOption(string label, ParameterRuleOperator value)
    {
        Label = label;
        Value = value;
    }

    /// <summary>The operators offered by the filter rule builder.</summary>
    public static IReadOnlyList<FilterOperatorOption> All { get; } = new[]
    {
        new FilterOperatorOption("Равно", ParameterRuleOperator.Equals),
        new FilterOperatorOption("Не равно", ParameterRuleOperator.NotEquals),
        new FilterOperatorOption("Больше", ParameterRuleOperator.Greater),
        new FilterOperatorOption("Меньше", ParameterRuleOperator.Less),
        new FilterOperatorOption("Не меньше", ParameterRuleOperator.GreaterOrEqual),
        new FilterOperatorOption("Не больше", ParameterRuleOperator.LessOrEqual),
        new FilterOperatorOption("Содержит", ParameterRuleOperator.Contains),
        new FilterOperatorOption("Не содержит", ParameterRuleOperator.NotContains),
        new FilterOperatorOption("Параметр существует", ParameterRuleOperator.Exists)
    };

    public string Label { get; }

    public ParameterRuleOperator Value { get; }
}
