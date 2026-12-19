using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     The pseudo-parameter rules of the element filter: «Имя» and «Категория» address
///     <see cref="Element.Name" /> and the category name, which have no <see cref="BuiltInParameter" />,
///     so such rules cannot become a native filter and are matched client-side instead.
/// </summary>
internal static class PseudoParameterRules
{
    // Element.Name and Category have no BuiltInParameter, so pseudo-parameter filter rules address
    // them by these fixed strings. The filter builder offers the Russian and English variants; for
    // other Revit locales only these two pairs are recognized, everything else is localized via
    // LabelUtils.
    private const string NameParameter = "Имя";
    private const string NameParameterEn = "Name";
    private const string CategoryParameter = "Категория";
    private const string CategoryParameterEn = "Category";

    /// <summary>All offered pseudo-parameter names, for the filter builder's parameter list.</summary>
    public static IReadOnlyList<string> Names { get; } = new[] { NameParameter, NameParameterEn, CategoryParameter, CategoryParameterEn };

    /// <summary>
    ///     Whether the name is one of the pseudo-parameter names. The caller additionally checks that
    ///     no real parameter with this name exists: a real parameter takes precedence over the
    ///     pseudo one.
    /// </summary>
    public static bool IsPseudoName(string parameterName) =>
        string.Equals(parameterName, NameParameter, StringComparison.OrdinalIgnoreCase)
        || string.Equals(parameterName, NameParameterEn, StringComparison.OrdinalIgnoreCase)
        || string.Equals(parameterName, CategoryParameter, StringComparison.OrdinalIgnoreCase)
        || string.Equals(parameterName, CategoryParameterEn, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Whether the element satisfies every pseudo-parameter rule: the category rule reads the
    ///     element's category name, the name rule the element's name. An element without a category
    ///     fails a positive category rule but satisfies a negated one — it contains nothing, so it
    ///     does not contain the searched text.
    /// </summary>
    public static bool Matches(Element element, IReadOnlyList<ElementFilterRule> pseudoRules)
    {
        foreach (var rule in pseudoRules)
        {
            var actual = IsCategoryName(rule.ParameterName) ? element.Category?.Name : element.Name;
            if (actual is null) return rule.Operator == ElementFilterOperator.NotContains;
            if (!RuleMatches(rule, actual)) return false;
        }

        return true;
    }

    private static bool IsCategoryName(string parameterName) =>
        string.Equals(parameterName, CategoryParameter, StringComparison.OrdinalIgnoreCase)
        || string.Equals(parameterName, CategoryParameterEn, StringComparison.OrdinalIgnoreCase);

    private static bool RuleMatches(ElementFilterRule rule, string actual)
    {
        var match = rule.Operator switch
        {
            ElementFilterOperator.Equals => string.Equals(actual, rule.Value, StringComparison.OrdinalIgnoreCase),
            ElementFilterOperator.BeginsWith => actual.StartsWith(rule.Value, StringComparison.OrdinalIgnoreCase),
            ElementFilterOperator.EndsWith => actual.EndsWith(rule.Value, StringComparison.OrdinalIgnoreCase),
            _ => actual.IndexOf(rule.Value, StringComparison.OrdinalIgnoreCase) >= 0
        };

        // NotContains is the negation of Contains; the remaining operators match as-is.
        return rule.Operator == ElementFilterOperator.NotContains ? !match : match;
    }
}
