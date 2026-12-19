using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Core.Filtering;

/// <summary>
///     How the Revit adapter compares a rule value: text operators, numeric operators, or the
///     presence check that compares no value at all.
/// </summary>
public enum RuleOperatorGroup
{
    Text,

    Numeric,

    Presence
}

/// <summary>
///     One classified filter rule: the rule itself, whether it reads a pseudo parameter, and which
///     comparison family the adapter should use.
/// </summary>
public sealed class RulePlan
{
    public RulePlan(
        ParameterEqualityRule rule,
        bool isPseudo,
        RuleOperatorGroup operatorGroup,
        bool supportsNumericComparison)
    {
        Rule = rule ?? throw new ArgumentNullException(nameof(rule));
        IsPseudo = isPseudo;
        OperatorGroup = operatorGroup;
        SupportsNumericComparison = supportsNumericComparison;
    }

    public ParameterEqualityRule Rule { get; }

    /// <summary>Whether <see cref="Rule" /> reads a pseudo parameter instead of a real one.</summary>
    public bool IsPseudo { get; }

    /// <summary>The operator family: text operators or ordering operators.</summary>
    public RuleOperatorGroup OperatorGroup { get; }

    /// <summary>
    ///     Whether the rule can compare numbers: every operator except <see cref="ParameterRuleOperator.Contains" />,
    ///     <see cref="ParameterRuleOperator.NotContains" /> and the presence check
    ///     <see cref="ParameterRuleOperator.Exists" />. Equality counts as numeric — on a numeric
    ///     parameter it compares numbers, not formatted text.
    /// </summary>
    public bool SupportsNumericComparison { get; }
}

/// <summary>
///     Classifies filter rules for the Revit adapter. Pure: it never touches the Revit API, so the
///     classification is unit-testable without Revit.
/// </summary>
public static class FilterPlan
{
    /// <summary>
    ///     Classifies every rule in order. Rules are not combined here: <see cref="ElementFilterLogic" />
    ///     decides whether they form an AND or an OR set.
    /// </summary>
    public static IReadOnlyList<RulePlan> Plan(IReadOnlyList<ParameterEqualityRule> rules)
    {
        if (rules is null) throw new ArgumentNullException(nameof(rules));
        if (rules.Any(rule => rule is null))
            throw new ArgumentException("Rules cannot contain null entries", nameof(rules));

        return rules
            .Select(rule => new RulePlan(
                rule,
                PseudoParameter.IsPseudoName(rule.ParameterName),
                GroupOf(rule.Operator),
                rule.Operator is not (ParameterRuleOperator.Contains or ParameterRuleOperator.NotContains or ParameterRuleOperator.Exists)))
            .ToArray();
    }

    /// <summary>
    ///     Normalizes a pseudo-parameter name (canonical English name or any localized alias) to its
    ///     canonical English identifier, so persisted configurations stay language-independent. A
    ///     name that is not a pseudo parameter is returned unchanged.
    /// </summary>
    public static string NormalizeParameterName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return name ?? string.Empty;

        foreach (var parameter in PseudoParameter.Catalog)
        {
            if (parameter.Matches(name, StringComparison.OrdinalIgnoreCase))
                return parameter.CanonicalName;
        }

        // IsNullOrWhiteSpace carries no NotNullWhen annotation on netstandard2.0.
        return name!;
    }

    private static RuleOperatorGroup GroupOf(ParameterRuleOperator @operator) => @operator switch
    {
        ParameterRuleOperator.Equals
            or ParameterRuleOperator.NotEquals
            or ParameterRuleOperator.Contains
            or ParameterRuleOperator.NotContains => RuleOperatorGroup.Text,

        ParameterRuleOperator.Greater
            or ParameterRuleOperator.Less
            or ParameterRuleOperator.GreaterOrEqual
            or ParameterRuleOperator.LessOrEqual => RuleOperatorGroup.Numeric,

        ParameterRuleOperator.Exists => RuleOperatorGroup.Presence,

        _ => throw new ArgumentOutOfRangeException(nameof(@operator), @operator, null)
    };
}
