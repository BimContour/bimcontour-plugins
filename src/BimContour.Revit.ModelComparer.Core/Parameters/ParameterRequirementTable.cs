using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.ModelComparer.Core.Classification;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     The required parameters of every classifier code of a classifier table («Таблица по заполнению
///     BIM-модели»). A code's requirement is the union of the active checkboxes over all rows of the
///     code; the computed parameters Revit fills itself are never required. The rows without a code
///     («Помещения») form a per-category requirement instead.
/// </summary>
public sealed class ParameterRequirementTable
{
    // Both spellings: the real table header writes «Объем», the specs write «Объём».
    private static readonly HashSet<string> ComputedParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "Объем",
        "Объём",
        "Площадь",
        "Длина",
        "Высота"
    };

    private readonly Dictionary<string, ParameterRequirement> _requirements;
    private readonly Dictionary<string, IReadOnlyList<string>> _categoryRequirements;

    /// <summary>Derives the requirements from the table rows.</summary>
    /// <param name="table">The parsed classifier table.</param>
    /// <exception cref="ArgumentNullException">The table is <see langword="null" />.</exception>
    public ParameterRequirementTable(ClassifierTable table)
    {
        if (table is null) throw new ArgumentNullException(nameof(table));

        var builders = new Dictionary<string, RequirementBuilder>(StringComparer.OrdinalIgnoreCase);
        var categoryBuilders = new Dictionary<string, ParameterUnionBuilder>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in table.Rows)
        {
            if (row.Code is null)
            {
                if (!categoryBuilders.TryGetValue(row.CategoryName, out var categoryBuilder))
                {
                    categoryBuilder = new ParameterUnionBuilder();
                    categoryBuilders.Add(row.CategoryName, categoryBuilder);
                }

                categoryBuilder.Add(row.Fields);
                continue;
            }

            if (!builders.TryGetValue(row.Code, out var builder))
            {
                builder = new RequirementBuilder(row.Code);
                builders.Add(row.Code, builder);
            }

            if (builder.Description.Length == 0) builder.Description = row.Description;

            builder.Add(row.Fields);
        }

        var requirements = builders.Values.Select(builder => builder.ToRequirement()).ToList();
        requirements.Sort((left, right) => string.CompareOrdinal(left.Code, right.Code));

        Codes = requirements.Select(requirement => requirement.Code).ToArray();
        _requirements = new Dictionary<string, ParameterRequirement>(requirements.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var requirement in requirements) _requirements.Add(requirement.Code, requirement);

        var categories = categoryBuilders.Keys.ToList();
        categories.Sort(string.CompareOrdinal);

        Categories = categories;
        _categoryRequirements = new Dictionary<string, IReadOnlyList<string>>(categories.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var category in categories)
        {
            _categoryRequirements.Add(category, categoryBuilders[category].ToParameterNames());
        }
    }

    /// <summary>The codes of the table, sorted ordinal.</summary>
    public IReadOnlyList<string> Codes { get; }

    /// <summary>
    ///     The distinct categories of the rows without a code, sorted ordinal; the room parameters are
    ///     required per category, e.g. «Помещения». Categories that differ only in case are one entry.
    /// </summary>
    public IReadOnlyList<string> Categories { get; }

    /// <summary>
    ///     Looks up the requirement of a code. The code comparison is ordinal and ignores case; a
    ///     <see langword="null" /> or blank code is not found.
    /// </summary>
    /// <param name="code">The classifier code.</param>
    /// <param name="requirement">The requirement; <see langword="null" /> when the code is not found.</param>
    /// <returns><see langword="true" /> when the table holds the code.</returns>
    public bool TryGet(string? code, out ParameterRequirement requirement)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            requirement = null!;
            return false;
        }

        if (_requirements.TryGetValue(code!.Trim(), out var found))
        {
            requirement = found;
            return true;
        }

        requirement = null!;
        return false;
    }

    /// <summary>The required parameter names of a code; empty when the table has no such code.</summary>
    /// <param name="code">The classifier code; a <see langword="null" /> or blank code has no requirement.</param>
    public IReadOnlyList<string> RequiredParametersOf(string? code) =>
        TryGet(code, out var requirement) ? requirement.Parameters : Array.Empty<string>();

    /// <summary>
    ///     The required parameter names of the code-less rows of a category; empty when the table has
    ///     no such category. The category comparison is ordinal and ignores case.
    /// </summary>
    /// <param name="categoryName">The «Категория Revit» of the code-less rows, e.g. «Помещения».</param>
    public IReadOnlyList<string> RequiredParametersOfCategory(string? categoryName)
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return Array.Empty<string>();

        return _categoryRequirements.TryGetValue(categoryName!.Trim(), out var parameters)
            ? parameters
            : Array.Empty<string>();
    }

    /// <summary>The description of a code; empty when the table has no such code or no description.</summary>
    /// <param name="code">The classifier code; a <see langword="null" /> or blank code has no description.</param>
    public string DescriptionOf(string? code) =>
        TryGet(code, out var requirement) ? requirement.Description : string.Empty;

    /// <summary>Accumulates the requirement of one code over its rows.</summary>
    private sealed class RequirementBuilder
    {
        private readonly ParameterUnionBuilder _parameters = new();

        public RequirementBuilder(string code) => Code = code;

        public string Code { get; }

        public string Description { get; set; } = string.Empty;

        public void Add(IEnumerable<ClassifierFieldState> fields) => _parameters.Add(fields);

        public ParameterRequirement ToRequirement() => new(Code, Description, _parameters.ToParameterNames());
    }

    /// <summary>
    ///     Accumulates the checked, non-computed parameter names of the rows, keeping the order of their
    ///     first appearance; the same union serves a code and a category.
    /// </summary>
    private sealed class ParameterUnionBuilder
    {
        private readonly HashSet<string> _seenParameterNames = new(StringComparer.Ordinal);
        private readonly List<string> _parameterNames = new();

        public void Add(IEnumerable<ClassifierFieldState> fields)
        {
            foreach (var field in fields)
            {
                if (!field.Checked) continue;
                if (ComputedParameters.Contains(field.Name)) continue;
                if (_seenParameterNames.Add(field.Name)) _parameterNames.Add(field.Name);
            }
        }

        public IReadOnlyList<string> ToParameterNames() => _parameterNames;
    }
}
