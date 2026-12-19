using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     The validation rules derived from the classifier table: the valid classifier codes, the placeholder
///     codes accepted for any category, the codes mapped to every category, the required parameters
///     per code and category pair, and the allowed values per parameter. Build with
///     <see cref="ValidationRuleSetBuilder.Build" />.
/// </summary>
public sealed class ValidationRuleSet
{
    private static readonly IReadOnlySet<string> EmptyParameters =
        new ReadOnlySet<string>(new HashSet<string>(StringComparer.Ordinal));

    private readonly IReadOnlyDictionary<(string Code, string Category), IReadOnlySet<string>> _requiredParameters;
    private readonly IReadOnlyDictionary<string, IReadOnlySet<string>> _categoryRequiredParameters;
    private readonly IReadOnlyDictionary<string, IReadOnlySet<string>> _codesByCategory;

    internal ValidationRuleSet(
        IReadOnlySet<string> validCodes,
        IReadOnlySet<string> placeholderCodes,
        IReadOnlyDictionary<string, IReadOnlySet<string>> codesByCategory,
        IReadOnlyDictionary<(string Code, string Category), IReadOnlySet<string>> requiredParameters,
        IReadOnlyDictionary<string, IReadOnlySet<string>> categoryRequiredParameters,
        IReadOnlyDictionary<string, IReadOnlySet<string>> validValues)
    {
        ValidCodes = validCodes ?? throw new ArgumentNullException(nameof(validCodes));
        PlaceholderCodes = placeholderCodes ?? throw new ArgumentNullException(nameof(placeholderCodes));
        _codesByCategory = codesByCategory ?? throw new ArgumentNullException(nameof(codesByCategory));
        _requiredParameters = requiredParameters ?? throw new ArgumentNullException(nameof(requiredParameters));
        _categoryRequiredParameters = categoryRequiredParameters ?? throw new ArgumentNullException(nameof(categoryRequiredParameters));
        ValidValues = validValues ?? throw new ArgumentNullException(nameof(validValues));
    }

    /// <summary>The codes of all classifier table rows that hold a text code.</summary>
    public IReadOnlySet<string> ValidCodes { get; }

    /// <summary>
    ///     The placeholder codes accepted for the elements of any category (e.g. «999» — «не
    ///     классифицировано»): such a code is never an invalid code and needs no classifier table row.
    ///     Compared case-insensitively; empty when the user has not configured any.
    /// </summary>
    public IReadOnlySet<string> PlaceholderCodes { get; }

    /// <summary>
    ///     Whether the code passes the first validation stage: it is a code of a classifier table row or a
    ///     placeholder code accepted for any category. Whitespace is trimmed; an empty code is
    ///     never valid.
    /// </summary>
    /// <param name="code">The classifier code read from the element; may be <see langword="null" />.</param>
    public bool IsValidCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;

        var trimmed = code!.Trim();
        return ValidCodes.Contains(trimmed) || PlaceholderCodes.Contains(trimmed);
    }

    /// <summary>
    ///     Whether the code is a configured placeholder accepted for the elements of any category
    ///     (e.g. «999» — «не классифицировано»). Such a code needs no classifier table row and is never
    ///     wrong for a category. Whitespace is trimmed; comparison is case-insensitive.
    /// </summary>
    /// <param name="code">The classifier code read from the element; may be <see langword="null" />.</param>
    public bool IsPlaceholderCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;

        return PlaceholderCodes.Contains(code!.Trim());
    }

    /// <summary>
    ///     Whether any of the category aliases has rows with a code in the classifier table — the table maps
    ///     codes to the element's category. False when the category is absent from the table or has
    ///     only code-less rows (the rooms block): the table says nothing about the codes of such a
    ///     category, so its filled codes are only checked for existence.
    /// </summary>
    /// <param name="categories">The element's classifier table category aliases; may be empty.</param>
    public bool HasCodeCategoryRows(IReadOnlyList<string> categories)
    {
        if (categories is null || categories.Count == 0) return false;

        foreach (var category in categories)
        {
            if (string.IsNullOrWhiteSpace(category)) continue;
            if (_codesByCategory.ContainsKey(category.Trim())) return true;
        }

        return false;
    }

    /// <summary>
    ///     Whether the classifier table associates the code with any of the element's category aliases (the
    ///     row for the code names that category). Placeholder codes are accepted for every category.
    ///     False for an empty or unknown code and for a code the table lists only for other
    ///     categories.
    /// </summary>
    /// <param name="code">The classifier code read from the element; may be <see langword="null" />.</param>
    /// <param name="categories">The element's classifier table category aliases; may be empty.</param>
    public bool IsCodeAllowedForCategories(string? code, IReadOnlyList<string> categories)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;

        var trimmed = code!.Trim();
        if (PlaceholderCodes.Contains(trimmed)) return true;
        if (categories is null || categories.Count == 0) return false;

        foreach (var category in categories)
        {
            if (string.IsNullOrWhiteSpace(category)) continue;
            if (_codesByCategory.TryGetValue(category.Trim(), out var codes) && codes.Contains(trimmed))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     The allowed values by parameter name: every non-empty paired value of the whole table,
    ///     including rows without a code. A parameter missing here is not checked for its value.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> ValidValues { get; }

    /// <summary>
    ///     The union of the checked parameters of the rows matching the code and any of the category
    ///     aliases. One Revit category may map to several classifier table names (e.g. «Крыши» and «Кровля»),
    ///     so the rules of every alias are united. The computed fields (volume, area, length, height)
    ///     are excluded: Revit calculates them. Returns an empty set when the code or the categories
    ///     have no rows, or either argument is empty.
    /// </summary>
    /// <param name="code">The classifier code; whitespace is treated as no code.</param>
    /// <param name="categories">The classifier table category aliases of the element; may be empty.</param>
    public IReadOnlySet<string> GetRequiredParameters(string? code, IReadOnlyList<string> categories)
    {
        if (string.IsNullOrWhiteSpace(code) || categories is null || categories.Count == 0)
            return EmptyParameters;

        IReadOnlySet<string>? first = null;
        HashSet<string>? union = null;
        foreach (var category in categories)
        {
            if (string.IsNullOrWhiteSpace(category)) continue;

            if (!_requiredParameters.TryGetValue((code!.Trim(), category!.Trim()), out var parameters))
                continue;

            // A single matching alias returns the stored set as is; only the second match needs
            // the union copy.
            if (first is null)
            {
                first = parameters;
                continue;
            }

            union ??= new HashSet<string>(first, StringComparer.Ordinal);
            union.UnionWith(parameters);
        }

        if (union is not null) return new ReadOnlySet<string>(union);
        return first ?? EmptyParameters;
    }

    /// <summary>
    ///     Whether any of the category aliases has rows without a code (e.g. the rooms block of the
    ///     classifier table). Such categories are validated by their category rules instead of a code.
    /// </summary>
    public bool HasCategoryRules(IReadOnlyList<string> categories)
    {
        if (categories is null || categories.Count == 0) return false;

        foreach (var category in categories)
        {
            if (string.IsNullOrWhiteSpace(category)) continue;
            if (_categoryRequiredParameters.ContainsKey(category.Trim())) return true;
        }

        return false;
    }

    /// <summary>
    ///     The union of the checked parameters of the code-less rows of any of the category aliases.
    ///     Returns an empty set when the categories have no code-less rows.
    /// </summary>
    /// <param name="categories">The classifier table category aliases of the element; may be empty.</param>
    public IReadOnlySet<string> GetCategoryRequiredParameters(IReadOnlyList<string> categories)
    {
        if (categories is null || categories.Count == 0) return EmptyParameters;

        IReadOnlySet<string>? first = null;
        HashSet<string>? union = null;
        foreach (var category in categories)
        {
            if (string.IsNullOrWhiteSpace(category)) continue;

            if (!_categoryRequiredParameters.TryGetValue(category.Trim(), out var parameters))
                continue;

            if (first is null)
            {
                first = parameters;
                continue;
            }

            union ??= new HashSet<string>(first, StringComparer.Ordinal);
            union.UnionWith(parameters);
        }

        if (union is not null) return new ReadOnlySet<string>(union);
        return first ?? EmptyParameters;
    }

    /// <summary>Whether the classifier table lists allowed values for the parameter.</summary>
    public bool IsValueChecked(string parameterName)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return false;

        return ValidValues.ContainsKey(parameterName.Trim());
    }
}
