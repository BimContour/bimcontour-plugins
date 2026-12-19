using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     The element snapshot the validation engine reads: the identifying fields shown in the report
///     and the parameter values already read by the Revit layer.
/// </summary>
public sealed class ElementData
{
    /// <summary>
    ///     Creates the element snapshot.
    /// </summary>
    /// <param name="uniqueId">The Revit unique id used to select the element in the model.</param>
    /// <param name="elementId">The Revit element id.</param>
    /// <param name="name">The element name («Имя»).</param>
    /// <param name="familyName">The family name, empty for non-family elements.</param>
    /// <param name="typeName">The type name («Типоразмер»).</param>
    /// <param name="categoryName">The display name of the element category.</param>
    /// <param name="ruleCategories">
    ///     The classifier table category aliases the rules are looked up by; empty when the category has no
    ///     rules. One Revit category may have several aliases (e.g. «Крыши» and «Кровля»).
    /// </param>
    /// <param name="codeParameterExists">Whether the category has the code parameter at all.</param>
    /// <param name="code">The code value read from the element type, or <see langword="null" />.</param>
    /// <param name="values">
    ///     The parameter values by parameter name; <see langword="null" /> means the parameter or its
    ///     value is absent.
    /// </param>
    public ElementData(
        string uniqueId,
        long elementId,
        string name,
        string familyName,
        string typeName,
        string categoryName,
        IReadOnlyList<string> ruleCategories,
        bool codeParameterExists,
        string? code,
        IReadOnlyDictionary<string, string?> values)
    {
        UniqueId = uniqueId ?? throw new ArgumentNullException(nameof(uniqueId));
        ElementId = elementId;
        Name = name ?? string.Empty;
        FamilyName = familyName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        CategoryName = categoryName ?? string.Empty;
        RuleCategories = NormalizeCategories(
            ruleCategories ?? throw new ArgumentNullException(nameof(ruleCategories)));
        CodeParameterExists = codeParameterExists;
        Code = code;
        Values = values ?? throw new ArgumentNullException(nameof(values));
    }

    /// <summary>The Revit unique id.</summary>
    public string UniqueId { get; }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The element name.</summary>
    public string Name { get; }

    /// <summary>The family name; empty for non-family elements.</summary>
    public string FamilyName { get; }

    /// <summary>The type name.</summary>
    public string TypeName { get; }

    /// <summary>The display name of the element category for the report table.</summary>
    public string CategoryName { get; }

    /// <summary>
    ///     The classifier table category aliases used to look up the validation rules; empty when the category
    ///     has none. The rules of every alias are united.
    /// </summary>
    public IReadOnlyList<string> RuleCategories { get; }

    /// <summary>Whether the category has the code parameter at all.</summary>
    public bool CodeParameterExists { get; }

    /// <summary>The code value read from the element type; <see langword="null" /> when absent.</summary>
    public string? Code { get; }

    /// <summary>
    ///     The parameter values by parameter name. <see langword="null" /> means the parameter does not
    ///     exist on the element or its type, or has no value.
    /// </summary>
    public IReadOnlyDictionary<string, string?> Values { get; }

    private static IReadOnlyList<string> NormalizeCategories(IReadOnlyList<string> categories)
    {
        var normalized = new List<string>(categories.Count);
        foreach (var category in categories)
        {
            if (string.IsNullOrWhiteSpace(category)) continue;

            var trimmed = category.Trim();
            if (!normalized.Contains(trimmed)) normalized.Add(trimmed);
        }

        return normalized.Count == 0 ? Array.Empty<string>() : normalized.AsReadOnly();
    }
}
