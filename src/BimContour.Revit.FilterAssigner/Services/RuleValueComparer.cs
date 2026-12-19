using System;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Compares a value read from the model with a filter rule, following the ModPlus semantics:
///     numbers compare numerically (within the rule tolerance), everything else compares as text.
/// </summary>
internal static class RuleValueComparer
{
    /// <summary>
    ///     Compares a text representation of a value. When both sides parse as numbers and the
    ///     operator is numeric-capable, the comparison is numeric; otherwise it is case-insensitive
    ///     text. A missing value matches <see cref="ParameterRuleOperator.NotEquals" /> and
    ///     <see cref="ParameterRuleOperator.NotContains" /> only.
    /// </summary>
    public static bool Matches(string? actual, ParameterEqualityRule rule)
    {
        if (actual is null) return rule.Operator is ParameterRuleOperator.NotEquals or ParameterRuleOperator.NotContains;

        if (IsNumericOperator(rule.Operator) &&
            NumericTextParser.TryParseNumber(actual, out var actualNumber, out _) &&
            NumericTextParser.TryParseNumber(rule.Value, out var ruleNumber, out _))
        {
            return MatchesNumeric(actualNumber, ruleNumber, rule);
        }

        return rule.Operator switch
        {
            ParameterRuleOperator.Equals => string.Equals(actual, rule.Value, StringComparison.OrdinalIgnoreCase),
            ParameterRuleOperator.NotEquals => !string.Equals(actual, rule.Value, StringComparison.OrdinalIgnoreCase),
            ParameterRuleOperator.Contains => actual.IndexOf(rule.Value, StringComparison.OrdinalIgnoreCase) >= 0,
            ParameterRuleOperator.NotContains => actual.IndexOf(rule.Value, StringComparison.OrdinalIgnoreCase) < 0,
            _ => false
        };
    }

    /// <summary>
    ///     Compares values as text only — no numeric recognition. Used for string-storage parameters
    ///     and for <see cref="ParameterRuleOperator.Contains" /> / <see cref="ParameterRuleOperator.NotContains" />,
    ///     where «10» and «10.0» are different values.
    /// </summary>
    public static bool MatchesText(string? actual, ParameterEqualityRule rule)
    {
        if (actual is null) return rule.Operator is ParameterRuleOperator.NotEquals or ParameterRuleOperator.NotContains;

        return rule.Operator switch
        {
            ParameterRuleOperator.Equals => string.Equals(actual, rule.Value, StringComparison.OrdinalIgnoreCase),
            ParameterRuleOperator.NotEquals => !string.Equals(actual, rule.Value, StringComparison.OrdinalIgnoreCase),
            ParameterRuleOperator.Contains => actual.IndexOf(rule.Value, StringComparison.OrdinalIgnoreCase) >= 0,
            ParameterRuleOperator.NotContains => actual.IndexOf(rule.Value, StringComparison.OrdinalIgnoreCase) < 0,
            _ => false
        };
    }

    /// <summary>
    ///     Compares the value of a text-storage parameter. Text operators keep their text semantics
    ///     («10» and «10.0» are different strings), while the ordering operators compare numbers:
    ///     a text parameter often stores a numeric code (a storey number such as «-3» or «10»), and
    ///     a lexicographic «10» &lt; «2» would select the wrong set. A value that does not parse as a
    ///     number never satisfies an ordering operator.
    /// </summary>
    public static bool MatchesString(string? actual, ParameterEqualityRule rule)
    {
        if (actual is null) return rule.Operator is ParameterRuleOperator.NotEquals or ParameterRuleOperator.NotContains;

        if (IsOrderingOperator(rule.Operator) &&
            NumericTextParser.TryParseNumber(actual, out var actualNumber, out _) &&
            NumericTextParser.TryParseNumber(rule.Value, out var ruleNumber, out _))
        {
            return MatchesNumeric(actualNumber, ruleNumber, rule);
        }

        return MatchesText(actual, rule);
    }

    /// <summary>Compares two numbers with the rule operator; equality uses the rule tolerance.</summary>
    public static bool MatchesNumeric(double actual, double expected, ParameterEqualityRule rule)
    {
        var tolerance = rule.Tolerance;
        return rule.Operator switch
        {
            ParameterRuleOperator.Equals => Math.Abs(actual - expected) < tolerance,
            ParameterRuleOperator.NotEquals => Math.Abs(actual - expected) >= tolerance,
            ParameterRuleOperator.Greater => actual > expected,
            ParameterRuleOperator.Less => actual < expected,
            ParameterRuleOperator.GreaterOrEqual => actual >= expected,
            ParameterRuleOperator.LessOrEqual => actual <= expected,
            _ => false
        };
    }

    /// <summary>
    ///     Parses the boolean spellings the filter UI accepts: «Да»/«Нет», true/false, yes/no and 1/0,
    ///     case-insensitively in Russian and English.
    /// </summary>
    public static bool TryParseBoolean(string? text, out bool value)
    {
        value = false;
        if (string.IsNullOrWhiteSpace(text)) return false;

        // IsNullOrWhiteSpace carries no NotNullWhen annotation on netstandard2.0.
        var normalized = text!.Trim();
        if (string.Equals(normalized, "Да", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "yes", StringComparison.OrdinalIgnoreCase) ||
            normalized == "1")
        {
            value = true;
            return true;
        }

        if (string.Equals(normalized, "Нет", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "false", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "no", StringComparison.OrdinalIgnoreCase) ||
            normalized == "0")
        {
            return true;
        }

        return false;
    }

    private static bool IsNumericOperator(ParameterRuleOperator @operator) => @operator is
        ParameterRuleOperator.Equals or
        ParameterRuleOperator.NotEquals or
        ParameterRuleOperator.Greater or
        ParameterRuleOperator.Less or
        ParameterRuleOperator.GreaterOrEqual or
        ParameterRuleOperator.LessOrEqual;

    /// <summary>The operators that order values: «Больше», «Меньше» and their inclusive forms.</summary>
    private static bool IsOrderingOperator(ParameterRuleOperator @operator) => @operator is
        ParameterRuleOperator.Greater or
        ParameterRuleOperator.Less or
        ParameterRuleOperator.GreaterOrEqual or
        ParameterRuleOperator.LessOrEqual;
}
