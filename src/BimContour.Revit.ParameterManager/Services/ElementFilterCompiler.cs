using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.Services;

/// <summary>
///     Resolves the element scope of a transfer operation: all model instances, the active view, or
///     a user filter compiled into native Revit filters with client-side pseudo-parameter rules.
/// </summary>
internal sealed class ElementFilterCompiler
{
    public IReadOnlyList<Element> Resolve(Document document, ElementScope scope)
    {
        switch (scope.Kind)
        {
            case ScopeKind.AllInProject:
                return document.CollectElements().Instances().ToElements().ToList();
            case ScopeKind.ActiveView:
                return document.CollectElements(document.ActiveView).ToElements().ToList();
            case ScopeKind.ByFilter:
                var definition = scope.Filter ?? ElementFilterDefinition.Empty;
                if (definition.IsEmpty)
                    return document.CollectElements().Instances().ToElements().ToList();

                // Pseudo-parameter rules («Имя», «Категория») have no BuiltInParameter, so they
                // cannot become a native filter; they are applied as a client-side predicate after
                // the native filter built from the remaining rules.
                var pseudoRules = definition.Rules.Where(rule => IsPseudoRule(document, rule)).ToList();
                var realRules = definition.Rules.Count - pseudoRules.Count;

                var filter = CompileFilter(document, definition);
                IEnumerable<Element> elements;
                if (filter is not null)
                {
                    elements = document.CollectElements()
                        .WherePasses(filter)
                        .ToElements();
                }
                else if (realRules == 0 && definition.Categories.Count == 0)
                {
                    // Only pseudo-parameter rules: match them against all model instances.
                    elements = document.CollectElements().Instances().ToElements();
                }
                else
                {
                    // No native filter could be built: the categories or the real rules do not
                    // resolve in this document, so nothing matches.
                    return Array.Empty<Element>();
                }

                return elements
                    .Where(element => pseudoRules.Count == 0 || PseudoParameterRules.Matches(element, pseudoRules))
                    .ToList();
            default:
                throw new ArgumentOutOfRangeException(nameof(scope));
        }
    }

    private static ElementFilter? CompileFilter(Document document, ElementFilterDefinition definition)
    {
        if (definition.IsEmpty) return null;

        var filters = new List<ElementFilter>();

        var categories = ResolveCategories(definition.Categories);
        if (categories.Count > 0)
            filters.Add(new ElementMulticategoryFilter(categories));

        foreach (var rule in definition.Rules)
        {
            // Pseudo-parameter rules are applied client-side in Resolve, never as native filters.
            if (IsPseudoRule(document, rule)) continue;

            var parameterId = ParameterIdByName(document, rule.ParameterName);
            // Pattern-match unwrap: on R24+ ElementId gains members (Value, GetValueOrDefault)
            // that shadow the nullable's own, so direct member access would resolve to them.
            if (parameterId is not { } id) continue; // a rule whose parameter is absent is skipped

            var provider = new ParameterValueProvider(id);
            var inverted = rule.Operator == ElementFilterOperator.NotContains;
            FilterStringRuleEvaluator evaluator = rule.Operator switch
            {
                ElementFilterOperator.Equals => new FilterStringEquals(),
                ElementFilterOperator.BeginsWith => new FilterStringBeginsWith(),
                ElementFilterOperator.EndsWith => new FilterStringEndsWith(),
                _ => new FilterStringContains()
            };

            filters.Add(new ElementParameterFilter(new FilterStringRule(provider, evaluator, rule.Value), inverted));
        }

        if (filters.Count == 0) return null;
        return filters.Count == 1 ? filters[0] : new LogicalAndFilter(filters);
    }

    /// <summary>
    ///     Whether the rule addresses a pseudo-parameter (element name or category) instead of a real
    ///     parameter; such rules are matched client-side, not by a native filter. A real
    ///     (shared/project/built-in) parameter with the same name takes precedence over the pseudo
    ///     one, so such a rule is compiled as a native filter.
    /// </summary>
    private static bool IsPseudoRule(Document document, ElementFilterRule rule) =>
        PseudoParameterRules.IsPseudoName(rule.ParameterName)
        && ParameterIdByName(document, rule.ParameterName) is null;

    private static List<BuiltInCategory> ResolveCategories(IReadOnlyList<string> names)
    {
        var categories = new List<BuiltInCategory>();
        foreach (var name in names)
        {
            if (Enum.TryParse<BuiltInCategory>(name, out var category))
                categories.Add(category);
        }

        return categories;
    }

    /// <summary>
    ///     Resolves a parameter display name to the <see cref="ElementId" /> a
    ///     <see cref="ParameterValueProvider" /> needs, by reading the parameter off the first element
    ///     that carries it, then falling back to the shared-parameter definition.
    /// </summary>
    private static ElementId? ParameterIdByName(Document document, string name)
    {
        foreach (var element in document.CollectElements().Instances().ToElements())
        {
            var parameter = element.FindParameter(name);
            if (parameter is not null) return parameter.Id;
        }

        foreach (var shared in document.CollectElements().OfClass<SharedParameterElement>().ToElements())
        {
            if (string.Equals(shared.Name, name, StringComparison.OrdinalIgnoreCase))
                return shared.Id;
        }

        return null;
    }
}
