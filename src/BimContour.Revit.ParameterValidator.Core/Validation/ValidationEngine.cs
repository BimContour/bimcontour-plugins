using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     Applies the classifier table rules to the element snapshots. The stages run in a fixed order:
///     participation, code, required parameters, allowed values. The code stage distinguishes an
///     empty code (<see cref="ValidationStatus.MissingCode" />) from a code the table does not map
///     to the element's category (<see cref="ValidationStatus.InvalidCode" />). A placeholder code
///     (e.g. «999» — «не классифицировано») is accepted for any category, so it passes the code
///     stage without a classifier table row. A missing required parameter and an invalid value can be found
///     together; the status then reports the missing parameter, and the invalid values are kept in
///     the record.
/// </summary>
public sealed class ValidationEngine
{
    /// <summary>
    ///     Validates the elements against the rules and aggregates the results.
    /// </summary>
    /// <param name="elements">The element snapshots in the model order.</param>
    /// <param name="rules">The rules derived from the classifier table.</param>
    /// <returns>The per-element records and the aggregate.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    public static ValidationReport Analyze(IReadOnlyList<ElementData> elements, ValidationRuleSet rules)
    {
        if (elements is null) throw new ArgumentNullException(nameof(elements));
        if (rules is null) throw new ArgumentNullException(nameof(rules));

        var records = new List<ElementRecord>(elements.Count);
        foreach (var element in elements)
            records.Add(AnalyzeElement(element, rules));

        return new ValidationReport(records, ValidationSummary.Create(records));
    }

    private static ElementRecord AnalyzeElement(ElementData element, ValidationRuleSet rules)
    {
        var code = NormalizeCode(element.Code);

        if (!element.CodeParameterExists && !rules.HasCategoryRules(element.RuleCategories))
            return CreateRecord(element, code, ValidationStatus.NotParticipating, null, null);

        if (code is not null)
        {
            // An element of a code-less category may still carry a code; it then follows the
            // ordinary code path. A placeholder code (e.g. «999» «не классифицировано») is valid
            // for the elements of any category, so it never fails the code stage.
            if (!rules.IsValidCode(code))
                return CreateRecord(element, code, ValidationStatus.InvalidCode, null, null);

            // The table maps codes to categories: a code it lists for other categories only is wrong
            // for the element. Categories without code rows in the table — absent from it or covered
            // only by the code-less rooms block — say nothing about their codes, so for them only the
            // existence of the code is checked.
            if (!rules.IsPlaceholderCode(code)
                && rules.HasCodeCategoryRows(element.RuleCategories)
                && !rules.IsCodeAllowedForCategories(code, element.RuleCategories))
            {
                return CreateRecord(element, code, ValidationStatus.InvalidCode, null, null);
            }

            return AnalyzeRules(element, code, rules.GetRequiredParameters(code, element.RuleCategories), rules);
        }

        // Categories whose classifier rows hold no codes (the rooms block) are validated by the category
        // rules instead of the code; the code parameter of such a category is not required. Every
        // other category with the code parameter reports the empty code.
        if (!rules.HasCategoryRules(element.RuleCategories))
            return CreateRecord(element, code, ValidationStatus.MissingCode, null, null);

        return AnalyzeRules(element, code, rules.GetCategoryRequiredParameters(element.RuleCategories), rules);
    }

    private static ElementRecord AnalyzeRules(
        ElementData element,
        string? code,
        IReadOnlySet<string> requiredParameters,
        ValidationRuleSet rules)
    {
        var missingParameters = FindMissingParameters(element, requiredParameters);
        var invalidValues = FindInvalidValues(element, rules);

        var status = missingParameters.Count > 0
            ? ValidationStatus.MissingRequired
            : invalidValues.Count > 0
                ? ValidationStatus.InvalidValue
                : ValidationStatus.Ok;

        return CreateRecord(element, code, status, missingParameters, invalidValues);
    }

    private static List<string> FindMissingParameters(ElementData element, IReadOnlySet<string> requiredParameters)
    {
        var missingParameters = new List<string>();
        foreach (var parameterName in requiredParameters)
        {
            if (!HasValue(element.Values, parameterName))
                missingParameters.Add(parameterName);
        }

        missingParameters.Sort(StringComparer.Ordinal);
        return missingParameters;
    }

    private static List<InvalidValue> FindInvalidValues(ElementData element, ValidationRuleSet rules)
    {
        var invalidValues = new List<InvalidValue>();
        foreach (var pair in rules.ValidValues)
        {
            var value = GetValue(element.Values, pair.Key);
            if (string.IsNullOrWhiteSpace(value)) continue;

            var trimmedValue = value!.Trim();
            if (!pair.Value.Contains(trimmedValue))
                invalidValues.Add(new InvalidValue(pair.Key, trimmedValue));
        }

        invalidValues.Sort((left, right) =>
            StringComparer.Ordinal.Compare(left.ParameterName, right.ParameterName));
        return invalidValues;
    }

    private static ElementRecord CreateRecord(
        ElementData element,
        string? code,
        ValidationStatus status,
        List<string>? missingParameters,
        List<InvalidValue>? invalidValues)
    {
        return new ElementRecord(
            element.UniqueId,
            element.ElementId,
            element.Name,
            element.FamilyName,
            element.TypeName,
            element.CategoryName,
            code,
            status,
            (IReadOnlyList<string>?)missingParameters ?? Array.Empty<string>(),
            (IReadOnlyList<InvalidValue>?)invalidValues ?? Array.Empty<InvalidValue>());
    }

    private static bool HasValue(IReadOnlyDictionary<string, string?> values, string parameterName)
    {
        return values.TryGetValue(parameterName, out var value) && !string.IsNullOrWhiteSpace(value);
    }

    private static string? GetValue(IReadOnlyDictionary<string, string?> values, string parameterName)
    {
        return values.TryGetValue(parameterName, out var value) ? value : null;
    }

    private static string? NormalizeCode(string? code)
    {
        return string.IsNullOrWhiteSpace(code) ? null : code!.Trim();
    }
}
