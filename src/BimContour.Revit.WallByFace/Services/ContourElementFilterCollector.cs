using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.WallByFace.Core.Definitions;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Reads the document elements the «Контур стен» filter selects: the candidates come from the chosen
///     model categories, then every <see cref="ParameterEqualityRule" /> is applied. Pseudo parameters
///     supported by this plugin: <c>ИД</c>, <c>ИД типа</c>, <c>Имя</c>, <c>Категория</c>.
/// </summary>
public sealed class ContourElementFilterCollector
{
    /// <summary>
    ///     Collects the elements the filter accepts, in the document order of their categories.
    ///     Without categories the filter selects nothing: «any category» would mean the whole model.
    /// </summary>
    /// <param name="document">The document to search.</param>
    /// <param name="filter">The filter definition (categories and rules).</param>
    /// <param name="scope">
    ///     The whole project or only the elements visible in the active view. A template view has no
    ///     own elements to select, so the whole project is searched instead.
    /// </param>
    public IReadOnlyList<Element> Collect(Document document, ElementFilterDefinition filter, SourceScope scope)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (filter is null) throw new ArgumentNullException(nameof(filter));

        var categories = ParseCategories(filter.CategoryKeys);
        if (categories.Count == 0) return Array.Empty<Element>();

        var activeView = document.ActiveView;
        var collector = scope == SourceScope.ActiveView && activeView is { IsTemplate: false }
            ? document.CollectElements(activeView.Id)
            : document.CollectElements();

        var result = new List<Element>();
        foreach (var element in collector.OfCategories(categories.ToArray()).Instances().ToElements())
        {
            if (element is null) continue;
            if (MatchesRules(document, element, filter)) result.Add(element);
        }

        return result;
    }

    /// <summary>Resolves the portable <c>BuiltInCategory</c> names of the filter into enum values.</summary>
    /// <param name="categoryKeys">The stored category keys; <see langword="null" /> selects nothing.</param>
    public static IReadOnlyList<BuiltInCategory> ParseCategories(IReadOnlyList<string>? categoryKeys)
    {
        var categories = new List<BuiltInCategory>();
        if (categoryKeys is null) return categories;

        foreach (var key in categoryKeys)
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            if (!Enum.TryParse(key, ignoreCase: true, out BuiltInCategory category)) continue;
            if (category == BuiltInCategory.INVALID) continue;
            if (!categories.Contains(category)) categories.Add(category);
        }

        return categories;
    }

    /// <summary>Applies the filter logic: AND requires every rule, OR accepts any of them.</summary>
    /// <param name="document">The document the element belongs to.</param>
    /// <param name="element">The element the rules are applied to.</param>
    /// <param name="filter">The filter definition holding the rules and the logic.</param>
    public static bool MatchesRules(Document document, Element element, ElementFilterDefinition filter)
    {
        if (filter.Rules.Count == 0) return true;

        if (filter.Logic == ElementFilterLogic.Or)
            return filter.Rules.Any(rule => MatchesRule(document, element, rule));

        return filter.Rules.All(rule => MatchesRule(document, element, rule));
    }

    /// <summary>
    ///     Applies one rule to one element. A rule over a parameter the element does not have never
    ///     matches (except <see cref="ParameterRuleOperator.Exists" /> which then fails by definition);
    ///     an unsupported pseudo parameter also never matches.
    /// </summary>
    /// <param name="document">The document the element belongs to.</param>
    /// <param name="element">The element the rule is applied to.</param>
    /// <param name="rule">The rule with its parameter name, operator and value.</param>
    public static bool MatchesRule(Document document, Element element, ParameterEqualityRule rule)
    {
        if (rule is null) throw new ArgumentNullException(nameof(rule));

        if (PseudoParameter.IsPseudoName(rule.ParameterName))
        {
            var pseudoValue = ReadPseudoValue(element, rule.ParameterName);
            if (pseudoValue is null) return false;
            return Compare(rule, pseudoValue);
        }

        var parameter = element.FindParameter(rule.ParameterName);
        if (rule.Operator == ParameterRuleOperator.Exists) return parameter is not null;
        if (parameter is null) return false;

        return Compare(rule, ReadParameterText(parameter));
    }

    /// <summary>Reads the value of a pseudo parameter; unsupported ones return <see langword="null" />.</summary>
    /// <param name="element">The element the pseudo parameter is computed for.</param>
    /// <param name="parameterName">The pseudo parameter name in English or Russian.</param>
    public static string? ReadPseudoValue(Element element, string parameterName)
    {
        if (Matches(parameterName, PseudoParameter.Id)) return ElementIdCompat.ToLong(element.Id).ToString();
        if (Matches(parameterName, PseudoParameter.TypeId)) return ElementIdCompat.ToLong(element.GetTypeId()).ToString();
        if (Matches(parameterName, PseudoParameter.Name)) return element.Name;
        if (Matches(parameterName, PseudoParameter.Category)) return element.Category?.Name;

        return null;
    }

    /// <summary>Reads a parameter as text: strings and value strings, ids as numbers.</summary>
    /// <param name="parameter">The parameter to read; <see langword="null" /> reads as empty.</param>
    public static string ReadParameterText(Parameter? parameter)
    {
        if (parameter is null) return string.Empty;

        try
        {
            return parameter.StorageType switch
            {
                StorageType.String => parameter.AsString() ?? string.Empty,
                StorageType.ElementId => ElementIdCompat.ToLong(parameter.AsElementId()).ToString(),
                _ => parameter.AsValueString() ?? string.Empty
            };
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // A parameter that cannot be read compares as empty rather than failing the whole run.
            return string.Empty;
        }
    }

    private static bool Compare(ParameterEqualityRule rule, string rawValue)
    {
        var expected = rule.Value.Trim();
        var actual = (rawValue ?? string.Empty).Trim();

        return rule.Operator switch
        {
            ParameterRuleOperator.Equals => string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
            ParameterRuleOperator.NotEquals => !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
            ParameterRuleOperator.Contains => actual.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0,
            ParameterRuleOperator.NotContains => actual.IndexOf(expected, StringComparison.OrdinalIgnoreCase) < 0,
            _ => false
        };
    }

    private static bool Matches(string? name, string canonicalName) =>
        PseudoParameter.Catalog.Any(entry =>
            string.Equals(entry.CanonicalName, canonicalName, StringComparison.Ordinal) &&
            entry.Matches(name, StringComparison.OrdinalIgnoreCase));
}
