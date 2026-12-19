using System;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>A comparison operator of a classification condition.</summary>
public enum ComparisonOperator
{
    /// <summary>The operator is not recognized.</summary>
    Unknown,

    /// <summary>Equality (<c>eq</c>).</summary>
    Equals,

    /// <summary>Inequality (<c>neq</c>/<c>ne</c>).</summary>
    NotEquals,

    /// <summary>The value is one of a list (<c>in</c>).</summary>
    In,

    /// <summary>The value is none of a list (<c>not in</c>).</summary>
    NotIn,

    /// <summary>The text contains a substring (<c>contains</c>).</summary>
    Contains,

    /// <summary>The text does not contain a substring (<c>not contains</c>).</summary>
    NotContains,

    /// <summary>Greater than (<c>gt</c>).</summary>
    GreaterThan,

    /// <summary>Greater than or equal (<c>ge</c>).</summary>
    GreaterOrEqual,

    /// <summary>Less than (<c>lt</c>).</summary>
    LessThan,

    /// <summary>Less than or equal (<c>le</c>).</summary>
    LessOrEqual,

    /// <summary>The property exists (<c>exists</c>).</summary>
    Exists
}

/// <summary>
///     Maps the report model's operator names (<c>eq</c>, <c>in</c>, <c>contains</c>) onto the
///     plugin's comparison operators.
/// </summary>
public static class ComparisonOperators
{
    /// <summary>Parses an operator name; an unknown name becomes <see cref="ComparisonOperator.Unknown" />.</summary>
    public static ComparisonOperator Parse(string? value)
    {
        var name = (value ?? string.Empty).Trim();
        return name.ToLowerInvariant() switch
        {
            "eq" or "=" or "==" or "equals" or "is" => ComparisonOperator.Equals,
            "neq" or "ne" or "!=" or "<>" or "notequals" => ComparisonOperator.NotEquals,
            "in" => ComparisonOperator.In,
            "notin" or "not in" => ComparisonOperator.NotIn,
            "contains" or "like" => ComparisonOperator.Contains,
            "notcontains" or "not contains" or "notlike" => ComparisonOperator.NotContains,
            "gt" or ">" => ComparisonOperator.GreaterThan,
            "ge" or ">=" => ComparisonOperator.GreaterOrEqual,
            "lt" or "<" => ComparisonOperator.LessThan,
            "le" or "<=" => ComparisonOperator.LessOrEqual,
            "exists" => ComparisonOperator.Exists,
            _ => ComparisonOperator.Unknown
        };
    }

    /// <summary>The Russian text of the operator for condition descriptions.</summary>
    public static string DisplayText(ComparisonOperator value) => value switch
    {
        ComparisonOperator.Equals => "=",
        ComparisonOperator.NotEquals => "≠",
        ComparisonOperator.In => "в списке",
        ComparisonOperator.NotIn => "не в списке",
        ComparisonOperator.Contains => "содержит",
        ComparisonOperator.NotContains => "не содержит",
        ComparisonOperator.GreaterThan => ">",
        ComparisonOperator.GreaterOrEqual => "≥",
        ComparisonOperator.LessThan => "<",
        ComparisonOperator.LessOrEqual => "≤",
        ComparisonOperator.Exists => "задан",
        _ => "?"
    };
}
