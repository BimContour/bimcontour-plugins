using System;

namespace BimContour.Revit.CodeSchedules.Core.CheckViews;

/// <summary>
///     The paired-value filter of a check view: the parameter whose values the code's table rows
///     list (e.g. «Demo_Тип помещения») and the single value the view isolates (e.g. «Собственник
///     (офис)»). A spec without a value filter is the code's plain check view.
/// </summary>
public sealed class CheckViewValueFilter
{
    /// <summary>
    ///     Creates the filter.
    /// </summary>
    /// <param name="parameterName">The parameter name from the table header, e.g. «Demo_Тип помещения».</param>
    /// <param name="value">The value the view isolates, e.g. «Собственник (офис)».</param>
    public CheckViewValueFilter(string parameterName, string value)
    {
        if (string.IsNullOrWhiteSpace(parameterName))
            throw new ArgumentException("The value filter parameter must not be empty.", nameof(parameterName));
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("The value filter value must not be empty.", nameof(value));

        ParameterName = parameterName!.Trim();
        Value = value!.Trim();
    }

    /// <summary>
    ///     The parameter name from the table header, e.g. «Demo_Тип помещения».
    /// </summary>
    public string ParameterName { get; }

    /// <summary>
    ///     The value the view isolates, e.g. «Собственник (офис)».
    /// </summary>
    public string Value { get; }
}
