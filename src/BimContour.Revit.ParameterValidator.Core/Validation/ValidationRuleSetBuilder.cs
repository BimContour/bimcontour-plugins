using System;
using System.Collections.Generic;
using BimContour.Revit.ParameterValidator.Core.Classification;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     Builds a <see cref="ValidationRuleSet" /> from a parsed classifier table.
/// </summary>
public sealed class ValidationRuleSetBuilder
{
    // Both spellings: the real table header writes «Объем» (as in CodeSchedules), the specs write
    // «Объём». Revit computes the field, so neither spelling may become a required parameter.
    private static readonly HashSet<string> ComputedParameters =
        new(StringComparer.OrdinalIgnoreCase) { "Объем", "Объём", "Площадь", "Длина", "Высота" };

    /// <summary>
    ///     Derives the rules from the table rows: valid codes, the placeholder codes accepted for any
    ///     category, the required parameters per code and category, the required parameters of the
    ///     code-less rows per category (the rooms block), and the allowed values per parameter.
    /// </summary>
    /// <param name="table">The parsed classifier table.</param>
    /// <param name="placeholderCodes">
    ///     Optional codes accepted for the elements of any category and never counted as invalid
    ///     (e.g. «999» — «не классифицировано»). They do not need a classifier table row. Comparison is
    ///     case-insensitive; blank entries are skipped.
    /// </param>
    /// <returns>The immutable rule set.</returns>
    /// <exception cref="ArgumentNullException">The table is <see langword="null" />.</exception>
    public static ValidationRuleSet Build(ClassifierTable table, IEnumerable<string>? placeholderCodes = null)
    {
        if (table is null) throw new ArgumentNullException(nameof(table));

        var validCodes = new HashSet<string>(StringComparer.Ordinal);
        var placeholders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var codesByCategory = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var requiredParameters = new Dictionary<(string Code, string Category), HashSet<string>>();
        var categoryRequiredParameters = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var validValues = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        if (placeholderCodes is not null)
        {
            foreach (var placeholderCode in placeholderCodes)
            {
                if (string.IsNullOrWhiteSpace(placeholderCode)) continue;
                placeholders.Add(placeholderCode!.Trim());
            }
        }

        foreach (var row in table.Rows)
        {
            if (row.Code is not null)
            {
                validCodes.Add(row.Code);
                GetOrAdd(codesByCategory, row.CategoryName).Add(row.Code);
            }

            CollectValidValues(row, validValues);

            var parameters = row.Code is null
                ? GetOrAdd(categoryRequiredParameters, row.CategoryName)
                : GetOrAdd(requiredParameters, (row.Code, row.CategoryName));

            foreach (var field in row.Fields)
            {
                if (field.Checked && !ComputedParameters.Contains(field.Name))
                    parameters.Add(field.Name);
            }
        }

        return new ValidationRuleSet(
            new ReadOnlySet<string>(validCodes),
            new ReadOnlySet<string>(placeholders),
            WrapCodesByCategory(codesByCategory),
            WrapRequired(requiredParameters),
            WrapCategoryRequired(categoryRequiredParameters),
            WrapValues(validValues));
    }

    private static HashSet<string> GetOrAdd<TKey>(
        Dictionary<TKey, HashSet<string>> dictionary, TKey key)
        where TKey : notnull
    {
        if (!dictionary.TryGetValue(key, out var parameters))
        {
            parameters = new HashSet<string>(StringComparer.Ordinal);
            dictionary.Add(key, parameters);
        }

        return parameters;
    }

    private static void CollectValidValues(ClassifierRow row, Dictionary<string, HashSet<string>> validValues)
    {
        foreach (var field in row.Fields)
        {
            if (field.Value is null) continue;

            if (!validValues.TryGetValue(field.Name, out var values))
            {
                values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                validValues.Add(field.Name, values);
            }

            values.Add(field.Value);
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlySet<string>> WrapCodesByCategory(
        Dictionary<string, HashSet<string>> codesByCategory)
    {
        var wrapped = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var pair in codesByCategory)
            wrapped.Add(pair.Key, new ReadOnlySet<string>(pair.Value));

        return wrapped;
    }

    private static IReadOnlyDictionary<(string Code, string Category), IReadOnlySet<string>> WrapRequired(
        Dictionary<(string Code, string Category), HashSet<string>> requiredParameters)
    {
        var wrapped = new Dictionary<(string Code, string Category), IReadOnlySet<string>>();
        foreach (var pair in requiredParameters)
            wrapped.Add(pair.Key, new ReadOnlySet<string>(pair.Value));

        return wrapped;
    }

    private static IReadOnlyDictionary<string, IReadOnlySet<string>> WrapCategoryRequired(
        Dictionary<string, HashSet<string>> categoryRequiredParameters)
    {
        var wrapped = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var pair in categoryRequiredParameters)
            wrapped.Add(pair.Key, new ReadOnlySet<string>(pair.Value));

        return wrapped;
    }

    private static IReadOnlyDictionary<string, IReadOnlySet<string>> WrapValues(
        Dictionary<string, HashSet<string>> validValues)
    {
        var wrapped = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var pair in validValues)
            wrapped.Add(pair.Key, new ReadOnlySet<string>(pair.Value));

        return wrapped;
    }
}
