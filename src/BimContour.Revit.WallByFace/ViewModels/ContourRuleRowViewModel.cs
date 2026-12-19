using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     One editable parameter rule of the «Контур стен» filter: the parameter name or pseudo
///     parameter, the comparison operator and the value to compare against.
/// </summary>
public sealed partial class ContourRuleRowViewModel : ObservableObject
{
    /// <summary>Creates the row.</summary>
    /// <param name="parameterName">The initial parameter name.</param>
    /// <param name="operatorValue">The initial operator value, the <c>int</c> of the core operator.</param>
    /// <param name="value">The initial comparison value.</param>
    public ContourRuleRowViewModel(string parameterName, int operatorValue, string value)
    {
        _parameterName = parameterName;
        _value = value;
        _operator = FindOperator(operatorValue);
    }

    /// <summary>
    ///     The parameter name; a real parameter name or a pseudo parameter name (ИД, ИД типа, Имя,
    ///     Категория).
    /// </summary>
    [ObservableProperty] private string _parameterName;

    /// <summary>The comparison value; not used by the «Параметр есть» operator.</summary>
    [ObservableProperty] private string _value;

    /// <summary>The comparison operator.</summary>
    [ObservableProperty] private OptionItem _operator;

    /// <summary>The selected operator as the core enum value.</summary>
    public int OperatorValue => Operator?.Value ?? 0;

    /// <summary>The operator choices, exposed for the combo box of the rules table.</summary>
    public static IReadOnlyList<OptionItem> OperatorChoices => ContourOptionCatalog.Operators;

    private static OptionItem FindOperator(int value)
    {
        foreach (var option in ContourOptionCatalog.Operators)
        {
            if (option.Value == value) return option;
        }

        return ContourOptionCatalog.Operators[0];
    }
}
