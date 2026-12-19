using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Translates between the persisted «Контур стен» settings of <see cref="AppSettings" /> and the
///     portable filter domain of <see cref="ElementFilterDefinition" /> shared with the other plugins.
/// </summary>
public static class ContourFilterDefinitionFactory
{
    /// <summary>Builds the contour filter definition out of the persisted settings.</summary>
    /// <param name="settings">The settings whose contour categories and rules form the filter.</param>
    public static ElementFilterDefinition FromSettings(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var rules = new List<ParameterEqualityRule>();
        foreach (var rule in settings.ContourRules)
        {
            if (string.IsNullOrWhiteSpace(rule.ParameterName)) continue;

            var @operator = Enum.IsDefined(typeof(ParameterRuleOperator), rule.Operator)
                ? (ParameterRuleOperator)rule.Operator
                : ParameterRuleOperator.Equals;

            rules.Add(new ParameterEqualityRule(rule.ParameterName.Trim(), rule.Value ?? string.Empty, @operator));
        }

        return new ElementFilterDefinition(settings.ContourCategoryKeys.ToList(), rules, ElementFilterLogic.And);
    }

    /// <summary>Stores the contour filter definition back into the persisted settings.</summary>
    /// <param name="definition">The filter definition to store.</param>
    /// <param name="settings">The settings that receive the contour categories and rules.</param>
    public static void ApplyToSettings(ElementFilterDefinition definition, AppSettings settings)
    {
        if (definition is null) throw new ArgumentNullException(nameof(definition));
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        settings.ContourCategoryKeys = definition.CategoryKeys.ToList();
        settings.ContourRules = definition.Rules
            .Select(rule => new FilterRuleSetting
            {
                ParameterName = rule.ParameterName,
                Operator = (int)rule.Operator,
                Value = rule.Value
            })
            .ToList();
    }
}
