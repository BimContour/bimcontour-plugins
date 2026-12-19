using System;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A single parameter-value rule of an element filter: a parameter addressed by its display name,
///     a string operator and a comparison value. Stored by name so presets stay valid across documents.
/// </summary>
public sealed class ElementFilterRule
{
    public ElementFilterRule(string parameterName, ElementFilterOperator @operator, string value)
    {
        ParameterName = string.IsNullOrWhiteSpace(parameterName)
            ? throw new ArgumentException("Parameter name is required", nameof(parameterName))
            : parameterName;
        Operator = @operator;
        Value = value ?? string.Empty;
    }

    public string ParameterName { get; }

    public ElementFilterOperator Operator { get; }

    public string Value { get; }
}
