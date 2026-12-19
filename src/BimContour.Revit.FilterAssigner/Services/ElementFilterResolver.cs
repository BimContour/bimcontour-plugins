using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Filtering;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Resolves an <see cref="AssignmentConfiguration" /> into the elements it selects. Categories,
///     string and numeric parameter rules and id rules become native Revit filters; pseudo
///     parameters and whatever cannot be compiled natively are evaluated client-side after the
///     native narrowing.
/// </summary>
public sealed class ElementFilterResolver
{
    private readonly ElementFilterRuleCompiler _ruleCompiler = new();
    private readonly PseudoParameterEvaluator _pseudoEvaluator = new();

    /// <summary>
    ///     Resolves the filter. A rule whose parameter does not exist anywhere in the document is
    ///     never skipped silently: it yields an empty result plus a warning, because silently
    ///     widening the set before writing values would be dangerous.
    /// </summary>
    public FilterResolution Resolve(Document document, AssignmentConfiguration configuration)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (configuration is null) throw new ArgumentNullException(nameof(configuration));

        var filter = configuration.Filter;
        var modelCategoryIds = ResolveModelCategoryIds(document);
        if (modelCategoryIds.Count == 0) return new FilterResolution(Array.Empty<Element>(), 0, null);

        var includedCategoryIds = ResolveCategoryIds(document, filter.CategoryKeys);
        if (filter.CategoryKeys.Count > 0 && includedCategoryIds.Count == 0)
            return new FilterResolution(Array.Empty<Element>(), 0, null);

        var plan = FilterPlan.Plan(filter.Rules);
        var nativeFilters = new List<ElementFilter>();
        var clientRules = new List<RulePlan>();
        var parameterCache = new Dictionary<string, FilterParameterInfo?>(StringComparer.OrdinalIgnoreCase);

        foreach (var rulePlan in plan)
        {
            var outcome = _ruleCompiler.Compile(
                document,
                rulePlan,
                filter.Logic,
                parameterCache,
                out var nativeFilter,
                out var warning);

            if (outcome == RuleCompilation.Unresolved)
                return new FilterResolution(Array.Empty<Element>(), 0, warning);

            if (outcome == RuleCompilation.Native)
                nativeFilters.Add(nativeFilter!);
            else
                clientRules.Add(rulePlan);
        }

        var collected = Collect(document, configuration.Scope, filter.Logic, modelCategoryIds, includedCategoryIds, nativeFilters);
        var matched = ApplyClientRules(collected, filter, includedCategoryIds, clientRules);

        // Exclusions are counted on the final matched set: an element of an excluded category that
        // never matched the rules (typical for OR) is not an exclusion.
        var excludedIds = ResolveCategoryIds(document, configuration.ExcludedCategories);
        var elements = ApplyExclusions(matched, excludedIds, out var excludedCount);

        return new FilterResolution(elements, excludedCount, null);
    }

    private static List<Element> Collect(
        Document document,
        AssignmentScope scope,
        ElementFilterLogic logic,
        List<ElementId> modelCategoryIds,
        List<ElementId> includedCategoryIds,
        List<ElementFilter> nativeFilters)
    {
        var filters = new List<ElementFilter> { new ElementMulticategoryFilter(modelCategoryIds) };
        if (logic == ElementFilterLogic.And && includedCategoryIds.Count > 0)
            filters.Add(new ElementMulticategoryFilter(includedCategoryIds));
        filters.AddRange(nativeFilters);

        var combined = filters.Count == 1 ? filters[0] : new LogicalAndFilter(filters);
        var collector = scope == AssignmentScope.ActiveView && document.ActiveView is not null
            ? document.CollectElements(document.ActiveView.Id)
            : document.CollectElements();

        return collector.WherePasses(combined).Instances().ToElements().ToList();
    }

    private static List<Element> ApplyExclusions(List<Element> elements, List<ElementId> excludedIds, out int excludedCount)
    {
        excludedCount = 0;
        if (excludedIds.Count == 0) return elements;

        var excluded = new HashSet<ElementId>(excludedIds);
        var kept = new List<Element>(elements.Count);
        foreach (var element in elements)
        {
            if (element.Category is { } category && excluded.Contains(category.Id))
            {
                excludedCount++;
                continue;
            }

            kept.Add(element);
        }

        return kept;
    }

    private List<Element> ApplyClientRules(
        List<Element> elements,
        ElementFilterDefinition filter,
        List<ElementId> includedCategoryIds,
        List<RulePlan> clientRules)
    {
        if (filter.Logic == ElementFilterLogic.And)
        {
            if (clientRules.Count == 0) return elements;
            return elements.Where(element => clientRules.All(rule => MatchesClient(element, rule))).ToList();
        }

        // OR: the category set and the rule set are alternatives, both evaluated client-side.
        var hasCategories = filter.CategoryKeys.Count > 0;
        var hasRules = clientRules.Count > 0;
        if (!hasCategories && !hasRules) return elements;

        var included = new HashSet<ElementId>(includedCategoryIds);
        return elements
            .Where(element =>
                (hasCategories && element.Category is { } category && included.Contains(category.Id)) ||
                (hasRules && clientRules.Any(rule => MatchesClient(element, rule))))
            .ToList();
    }

    private bool MatchesClient(Element element, RulePlan plan)
    {
        if (plan.IsPseudo) return _pseudoEvaluator.Matches(element, plan.Rule);

        var parameter = element.FindParameter(plan.Rule.ParameterName);

        // «Параметр существует» asks whether the parameter is present at all: an empty value still
        // counts, so the rule cannot be expressed by the value comparison below.
        if (plan.Rule.Operator == ParameterRuleOperator.Exists) return parameter is not null;

        // A parameter missing on this element follows the same negation semantics as everywhere
        // else: «не равно» and «не содержит» match, the positive operators do not.
        if (parameter is null) return RuleValueComparer.Matches(null, plan.Rule);

        return MatchesParameter(element.Document, parameter, plan.Rule);
    }

    private static bool MatchesParameter(Document document, Parameter parameter, ParameterEqualityRule rule)
    {
        // Contains/NotContains are always textual: the displayed text is what the user sees.
        if (rule.Operator is ParameterRuleOperator.Contains or ParameterRuleOperator.NotContains)
            return RuleValueComparer.MatchesText(parameter.AsValueString() ?? parameter.AsString(), rule);

        switch (parameter.StorageType)
        {
            case StorageType.Double:
                var outcome = RuleValueParser.TryParseInternal(document, parameter, rule.Value, out var number, out _);
                if (outcome == RuleValueParser.Outcome.Parsed)
                    return RuleValueComparer.MatchesNumeric(parameter.AsDouble(), number, rule);
                if (outcome == RuleValueParser.Outcome.UnknownUnit) return false;
                return RuleValueComparer.MatchesText(parameter.AsValueString(), rule);
            case StorageType.Integer:
                if (NumericTextParser.TryParseInteger(rule.Value, out var integer))
                    return RuleValueComparer.MatchesNumeric(parameter.AsInteger(), integer, rule);
                return RuleValueComparer.MatchesText(parameter.AsValueString(), rule);
            case StorageType.String:
                return RuleValueComparer.MatchesString(parameter.AsString(), rule);
            case StorageType.ElementId:
                return RuleValueComparer.MatchesText(parameter.AsValueString(), rule);
            default:
                return false;
        }
    }

    private static List<ElementId> ResolveModelCategoryIds(Document document)
    {
        // Subcategories are part of the model too: stairs runs and landings («Марши»/«Площадки»
        // under «Лестницы») are not in Settings.Categories, and a top-level-only set used to drop
        // them from every run without a word.
        return CategoryTree.EnumerateModel(document).Select(category => category.Id).ToList();
    }

    private static List<ElementId> ResolveCategoryIds(Document document, IReadOnlyList<string> names)
    {
        var ids = new List<ElementId>();
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!Enum.TryParse(name, true, out BuiltInCategory builtInCategory)) continue;
            if (builtInCategory == BuiltInCategory.INVALID) continue;

            ids.Add(builtInCategory.ToElementId());
        }

        // A parent category covers its subcategories: «Лестницы» selects the stairs components, and
        // excluding the parent skips them as well, exactly as the category tree works in Revit.
        return CategoryTree.ExpandToSubcategories(document, ids);
    }
}
