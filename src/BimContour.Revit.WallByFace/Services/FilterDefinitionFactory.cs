using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Translates between the persisted plugin settings and the portable filter domain of
///     <see cref="ElementFilterDefinition" /> shared with FilterAssigner.
/// </summary>
public static class FilterDefinitionFactory
{
    /// <summary>Builds the filter definition out of the persisted settings.</summary>
    public static ElementFilterDefinition FromSettings(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var rules = new List<ParameterEqualityRule>();
        foreach (var rule in settings.Rules)
        {
            if (string.IsNullOrWhiteSpace(rule.ParameterName)) continue;

            var @operator = Enum.IsDefined(typeof(ParameterRuleOperator), rule.Operator)
                ? (ParameterRuleOperator)rule.Operator
                : ParameterRuleOperator.Equals;

            rules.Add(new ParameterEqualityRule(rule.ParameterName.Trim(), rule.Value ?? string.Empty, @operator));
        }

        return new ElementFilterDefinition(settings.CategoryKeys.ToList(), rules, ElementFilterLogic.And);
    }

    /// <summary>Stores the filter definition back into the persisted settings.</summary>
    public static void ApplyToSettings(ElementFilterDefinition definition, AppSettings settings)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        settings.CategoryKeys = definition.CategoryKeys.ToList();
        settings.Rules = definition.Rules
            .Select(rule => new FilterRuleSetting
            {
                ParameterName = rule.ParameterName,
                Operator = (int)rule.Operator,
                Value = rule.Value
            })
            .ToList();
    }
}
