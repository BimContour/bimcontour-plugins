using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.CodeSchedules.Core.Naming;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     Builds the filters of a check view: one <see cref="ParameterFilterElement" /> per category of
///     the position, each covering a single category and matching the code parameter, plus — for a
///     value check view — the paired value parameter. Revit narrows a filter's parameter set by its
///     categories, and a type parameter such as «Код по классификатору» is not filterable across a
///     multi-category set, so a position spanning several categories gets one filter per category.
///     Each filter matches «the element's code differs from the position's code» (or, with a value,
///     «not (code equal and value equal)») and is applied with hidden visibility: the accepted
///     elements are hidden, so only the position's elements stay visible. A category the parameters
///     cannot filter is skipped and reported in the result's note; the caller hides it together with
///     the categories outside the position.
/// </summary>
internal sealed class CheckViewFilterBuilder
{
    /// <summary>
    ///     The separator between the view name and the category name in a filter name; the service
    ///     finds a view's filters of a previous run by this prefix.
    /// </summary>
    public const string FilterNameSeparator = " — ";

    private readonly Dictionary<(long CategoryId, string ParameterName), ResolvedParameter?> _categoryCache = new();
    private readonly Dictionary<string, ResolvedParameter?> _anywhereCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Document _document;
    private readonly string _codeParameterName;

    /// <summary>
    ///     Creates the builder for one batch of check views.
    /// </summary>
    /// <param name="document">The document the filters are created in.</param>
    /// <param name="codeParameterName">
    ///     The text parameter carrying the classifier code; every position category is filtered by
    ///     it, so a type parameter works in a multi-category position.
    /// </param>
    public CheckViewFilterBuilder(Document document, string codeParameterName)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        if (string.IsNullOrWhiteSpace(codeParameterName))
            throw new ArgumentException("Имя параметра кода не задано.", nameof(codeParameterName));

        _codeParameterName = codeParameterName;
    }

    /// <summary>
    ///     Builds the row's filters, one per position category, or reports why none could be built.
    /// </summary>
    /// <param name="row">The planned check view.</param>
    /// <param name="positionCategoryIds">
    ///     The position's resolved categories, or <see langword="null" /> when a category name did not
    ///     resolve — the builder then falls back to the categories the code parameter is bound to.
    /// </param>
    public FilterBuildResult Build(CheckViewSpec row, IReadOnlyList<ElementId>? positionCategoryIds)
    {
        if (row is null) throw new ArgumentNullException(nameof(row));

        var categories = positionCategoryIds is { Count: > 0 }
            ? positionCategoryIds.Distinct().ToList()
            : CandidateCategories(_codeParameterName);
        if (categories.Count == 0) return FilterBuildResult.WithoutFilter(MissingReason(_codeParameterName));

        var valueFilter = row.ValueFilter;
        var filters = new List<ParameterFilterElement>(categories.Count);
        var takenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var codeSkipped = new List<ElementId>();
        var valueSkipped = new List<ElementId>();
        var codeFound = 0;
        var codeFilterable = 0;
        var valueFound = 0;
        var valueFilterable = 0;
        var valueSameAsCode = false;

        foreach (var categoryId in categories)
        {
            var code = ResolveForCategory(categoryId, _codeParameterName);
            if (code is null)
            {
                codeSkipped.Add(categoryId);
                continue;
            }

            codeFound++;
            if (code.StorageType != StorageType.String)
            {
                codeSkipped.Add(categoryId);
                continue;
            }

            codeFilterable++;

            ResolvedParameter? value = null;
            if (valueFilter is not null)
            {
                value = ResolveForCategory(categoryId, valueFilter.ParameterName);
                if (value is null)
                {
                    valueSkipped.Add(categoryId);
                    continue;
                }

                valueFound++;
                if (value.StorageType != StorageType.String)
                {
                    valueSkipped.Add(categoryId);
                    continue;
                }

                valueFilterable++;
                if (value.Id == code.Id)
                {
                    valueSameAsCode = true;
                    valueSkipped.Add(categoryId);
                    continue;
                }
            }

            filters.Add(CreateFilter(row, categoryId, code, value, takenNames));
        }

        if (filters.Count == 0)
        {
            return FilterBuildResult.WithoutFilter(FailureReason(
                valueFilter, codeFound, codeFilterable, valueFound, valueFilterable, valueSameAsCode));
        }

        var notes = new List<string>(2);
        if (codeSkipped.Count > 0) AddNote(notes, HiddenCategoriesNote(codeSkipped, "коду"));
        if (valueFilter is not null && valueSkipped.Count > 0)
            AddNote(notes, HiddenCategoriesNote(valueSkipped, "значению"));

        return FilterBuildResult.WithFilters(filters, string.Join(" ", notes));
    }

    private static void AddNote(ICollection<string> notes, string note)
    {
        if (note.Length > 0) notes.Add(note);
    }

    /// <summary>
    ///     The reason the filters could not be built: the code parameter first, then the value one.
    ///     The messages are the user-facing notes of a view created without a filter.
    /// </summary>
    private string FailureReason(
        CheckViewValueFilter? valueFilter,
        int codeFound,
        int codeFilterable,
        int valueFound,
        int valueFilterable,
        bool valueSameAsCode)
    {
        if (codeFound == 0)
        {
            // The parameter may exist in the model yet be filterable only on other categories; that
            // is a different fix for the user (bind the parameter or pick another one) than a typo.
            return ResolveAnywhere(_codeParameterName) is null
                ? MissingReason(_codeParameterName)
                : $"Параметр «{_codeParameterName}» не фильтруем по категориям позиции — фильтр по коду невозможен.";
        }

        if (codeFilterable == 0) return NotTextReason(_codeParameterName, "коду");
        if (valueFilter is null) return MissingReason(_codeParameterName);

        var valueName = valueFilter.ParameterName;
        if (valueFound == 0)
        {
            return ResolveAnywhere(valueName) is null
                ? $"Параметр «{valueName}» не найден или не фильтруем по модельным категориям — фильтр по значению невозможен."
                : $"Параметр «{valueName}» не фильтруем по категориям позиции — фильтр по значению невозможен.";
        }

        if (valueFilterable == 0) return NotTextReason(valueName, "значению");
        if (valueSameAsCode)
            return $"Параметр значения «{valueName}» совпадает с параметром кода — фильтр по значению невозможен.";

        return $"Параметр «{valueName}» не фильтруем по категориям позиции — фильтр по значению невозможен.";
    }

    /// <summary>
    ///     Creates one category's filter: the code rule, the value rule when the row has a value
    ///     filter, and the inversion that turns «matches» into «hidden».
    /// </summary>
    private ParameterFilterElement CreateFilter(
        CheckViewSpec row,
        ElementId categoryId,
        ResolvedParameter code,
        ResolvedParameter? value,
        ISet<string> takenNames)
    {
        var name = FilterName(row, categoryId, takenNames);
        var rules = new List<FilterRule>
        {
            new FilterStringRule(new ParameterValueProvider(code.Id), new FilterStringEquals(), row.Code)
        };

        if (row.ValueFilter is { } valueFilter && value is not null)
        {
            rules.Add(new FilterStringRule(
                new ParameterValueProvider(value.Id), new FilterStringEquals(), valueFilter.Value));
        }

        // The filter is applied with hidden visibility: it hides the elements it matches. The plain
        // code filter therefore wraps the rule in an inverse rule and matches «code differs»; the
        // value filter matches «not (code equal and value equal)», so only the elements of the code
        // and the value stay visible.
        ElementParameterFilter filter = rules.Count == 1
            ? new ElementParameterFilter(new FilterInverseRule(rules[0]))
            : new ElementParameterFilter(rules, true);

        return ParameterFilterElement.Create(_document, name, new List<ElementId> { categoryId }, filter);
    }

    /// <summary>
    ///     The filter's document-unique name: the view name plus the category, so the filters of one
    ///     multi-category view are distinguishable. A repeated category name gets a numeric suffix.
    /// </summary>
    private string FilterName(CheckViewSpec row, ElementId categoryId, ISet<string> takenNames)
    {
        var categoryName = CategoryName(categoryId) ?? "категория";
        var baseName = RevitNameSanitizer.Sanitize(row.ViewName + FilterNameSeparator + categoryName, row.ViewName);

        var name = baseName;
        var index = 2;
        while (!takenNames.Add(name)) name = $"{baseName} ({index++})";

        return name;
    }

    /// <summary>
    ///     The note that lists the position categories without a filter; they are hidden on the view
    ///     (when the view type allows hiding them), so the note belongs to the outcome's message.
    /// </summary>
    private string HiddenCategoriesNote(IReadOnlyList<ElementId> categoryIds, string filterPart)
    {
        var names = categoryIds
            .Select(CategoryName)
            .Where(name => name is not null)
            .Select(name => $"«{name}»")
            .ToList();

        return names.Count == 0
            ? string.Empty
            : $"Категории без фильтра по {filterPart}: {string.Join(", ", names)}.";
    }

    /// <summary>
    ///     Resolves the named parameter for a single category: the parameter must be filterable on
    ///     that category, which is exactly what a single-category filter offers — including the type
    ///     parameters a multi-category filter refuses.
    /// </summary>
    private ResolvedParameter? ResolveForCategory(ElementId categoryId, string parameterName)
    {
        var key = (categoryId.ToLong(), parameterName.ToUpperInvariant());
        if (_categoryCache.TryGetValue(key, out var cached)) return cached;

        var filterable = ParameterFilterElement.GetFilterableParametersInCommon(
            _document, new List<ElementId> { categoryId });
        var match = filterable.FirstOrDefault(id => NameEquals(id, parameterName));
        var resolved = match is null ? null : new ResolvedParameter(match, StorageTypeOf(match));
        _categoryCache[key] = resolved;
        return resolved;
    }

    /// <summary>
    ///     Whether the parameter is filterable on any model category, so a missing value parameter is
    ///     reported as «not found» and one bound to other categories as «not filterable here».
    /// </summary>
    private ResolvedParameter? ResolveAnywhere(string parameterName)
    {
        if (_anywhereCache.TryGetValue(parameterName, out var cached)) return cached;

        ResolvedParameter? resolved = null;
        foreach (var categoryId in CandidateCategories(parameterName))
        {
            resolved = ResolveForCategory(categoryId, parameterName);
            if (resolved is not null) break;
        }

        _anywhereCache[parameterName] = resolved;
        return resolved;
    }

    private static string MissingReason(string parameterName) =>
        $"Параметр «{parameterName}» не найден или не фильтруем по модельным категориям.";

    private static string NotTextReason(string parameterName, string filterPart) =>
        $"Параметр «{parameterName}» не текстовый — фильтр по {filterPart} невозможен.";

    /// <summary>
    ///     The model categories the parameter is searched on: every filterable model category of the
    ///     document, narrowed to the parameter binding's categories when the parameter is bound to a
    ///     subset of them.
    /// </summary>
    private List<ElementId> CandidateCategories(string parameterName)
    {
        var modelIds = _document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList()
            .RemoveUnfilterableCategories()
            .ToList();

        foreach (var (definition, binding) in _document.ParameterBindings.EnumerateEntries())
        {
            if (!string.Equals(definition.Name, parameterName, StringComparison.OrdinalIgnoreCase)) continue;
            if (binding is not ElementBinding elementBinding) continue;

            var boundIds = elementBinding.Categories
                .EnumerateValues()
                .Select(category => category.Id)
                .ToHashSet();
            var narrowed = modelIds.Where(boundIds.Contains).ToList();
            return narrowed.Count > 0 ? narrowed : modelIds;
        }

        return modelIds;
    }

    /// <summary>
    ///     The parameter's localized name: the definition's name when the id resolves to a
    ///     <see cref="ParameterElement" /> (shared parameters), the built-in label otherwise.
    ///     Built-in ids are negative: on Revit 2022–2023 a negative id passed to
    ///     <see cref="Document.GetElement" /> throws instead of returning null.
    /// </summary>
    private bool NameEquals(ElementId id, string parameterName)
    {
        var name = ParameterNameOf(id);
        return name is not null && string.Equals(name, parameterName, StringComparison.OrdinalIgnoreCase);
    }

    private string? ParameterNameOf(ElementId id)
    {
        if (id.ToLong() > 0 && id.ToElement<ParameterElement>(_document) is { } parameterElement)
            return parameterElement.GetDefinition()?.Name;

        return ToBuiltInParameter(id)?.ToLabel();
    }

    /// <summary>
    ///     The value's storage type: text specs map to <see cref="StorageType.String" />; a built-in
    ///     parameter falls back to <see cref="Document.get_TypeOfStorage" />. Null means a type the
    ///     filter cannot match.
    /// </summary>
    private StorageType? StorageTypeOf(ElementId id)
    {
        if (id.ToLong() > 0 && id.ToElement<ParameterElement>(_document) is { } parameterElement)
        {
            var dataType = parameterElement.GetDefinition()?.GetDataType();
            if (dataType == SpecTypeId.String.Text || dataType == SpecTypeId.String.MultilineText) return StorageType.String;
            return null;
        }

        var builtIn = ToBuiltInParameter(id);
        return builtIn.HasValue ? _document.get_TypeOfStorage(builtIn.Value) : null;
    }

    /// <summary>
    ///     Casts the id to a <see cref="BuiltInParameter" />, guarding the int/long id API change and
    ///     undefined enum values.
    /// </summary>
    private static BuiltInParameter? ToBuiltInParameter(ElementId id)
    {
        var value = id.ToLong();
        if (value is < int.MinValue or > int.MaxValue) return null;
        var builtIn = (BuiltInParameter)(int)value;
        return Enum.IsDefined(typeof(BuiltInParameter), builtIn) ? builtIn : null;
    }

    private string? CategoryName(ElementId categoryId) => Category.GetCategory(_document, categoryId)?.Name;

    /// <summary>
    ///     A parameter resolved for one category: the provider id and its storage type.
    /// </summary>
    private sealed class ResolvedParameter
    {
        public ResolvedParameter(ElementId id, StorageType? storageType)
        {
            Id = id;
            StorageType = storageType;
        }

        public ElementId Id { get; }

        /// <summary>The value's storage type; null when the type is not a text one.</summary>
        public StorageType? StorageType { get; }
    }

    /// <summary>
    ///     The outcome of building a check view's filters: the created filters, the note about the
    ///     position categories left without a filter (empty when every category is filtered), and
    ///     the reason no filter could be built (empty when the filters exist).
    /// </summary>
    internal sealed class FilterBuildResult
    {
        private FilterBuildResult(IReadOnlyList<ParameterFilterElement> filters, string note, string reason)
        {
            Filters = filters;
            Note = note;
            Reason = reason;
        }

        /// <summary>The created filters, one per filtered position category.</summary>
        public IReadOnlyList<ParameterFilterElement> Filters { get; }

        /// <summary>
        ///     The note about the position categories left without a filter; those categories are
        ///     hidden on the view when the view type allows it.
        /// </summary>
        public string Note { get; }

        /// <summary>The reason no filter could be built; empty when <see cref="Filters" /> is not.</summary>
        public string Reason { get; }

        public static FilterBuildResult WithFilters(IReadOnlyList<ParameterFilterElement> filters, string note) =>
            new(filters, note, string.Empty);

        public static FilterBuildResult WithoutFilter(string reason) =>
            new(Array.Empty<ParameterFilterElement>(), string.Empty, reason);
    }
}
