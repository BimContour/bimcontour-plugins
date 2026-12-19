using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Builds the <see cref="ParameterFilterElement" /> of a check view: the section parameter
///     resolved among the parameters Revit can filter on, and the isolation rule «parameter differs
///     from the form's name», which — combined with the filter's hidden visibility — leaves only the
///     form's elements visible in the view.
/// </summary>
internal static class CheckViewFilterBuilder
{
    /// <summary>
    ///     The section parameter resolved for filtering: its provider id (usable in a
    ///     <see cref="ParameterValueProvider" /> for shared and built-in parameters), its storage type
    ///     and the model categories the parameter can filter on.
    /// </summary>
    internal sealed class ResolvedFilterParameter
    {
        public required ElementId Id { get; init; }

        /// <summary>The value's storage type; null when the type is not supported by the fill (not text/integer).</summary>
        public required StorageType? StorageType { get; init; }

        public required List<ElementId> Categories { get; init; }
    }

    /// <summary>
    ///     Resolves the named parameter, or null with a reason when it is not found or not filterable
    ///     on any model category. Shared and built-in parameters («Комментарии») are searched alike.
    /// </summary>
    public static ResolvedFilterParameter? Resolve(Document document, string parameterName, out string reason)
    {
        reason = string.Empty;

        var candidates = CandidateCategories(document, parameterName);
        if (candidates.Count == 0)
        {
            reason = $"Параметр «{parameterName}» не найден или не фильтруем по модельным категориям.";
            return null;
        }

        // One category at a time, not the whole set at once: a parameter that is missing on some
        // model category (built-in «Комментарии» is) never shows up in the set-common query, even
        // though it is perfectly filterable on the categories that do carry it.
        ElementId? parameterId = null;
        var filterableCategories = new List<ElementId>();
        foreach (var categoryId in candidates)
        {
            var filterable = ParameterFilterElement.GetFilterableParametersInCommon(document, new[] { categoryId });
            var match = filterable.FirstOrDefault(id => NameEquals(document, id, parameterName));
            if (match is null) continue;

            parameterId ??= match;
            if (match == parameterId) filterableCategories.Add(categoryId);
        }

        if (parameterId is not { } id || filterableCategories.Count == 0)
        {
            reason = $"Параметр «{parameterName}» не найден или не фильтруем по модельным категориям.";
            return null;
        }

        return new ResolvedFilterParameter
        {
            Id = id,
            StorageType = StorageTypeOf(document, id),
            Categories = filterableCategories
        };
    }

    /// <summary>
    ///     Builds the view filter, or null with a reason when the parameter or the value cannot be
    ///     filtered.
    /// </summary>
    public static ParameterFilterElement? Build(
        Document document,
        string parameterName,
        ResolvedFilterParameter parameter,
        CheckViewPlanRow row,
        out string reason)
    {
        reason = string.Empty;

        var rule = BuildRule(parameter, parameterName, row.FormName, row.FilterValue, out reason);
        if (rule is null) return null;

        // The ElementFilter-based overload is the one shared by all supported Revit versions.
        return ParameterFilterElement.Create(document, row.ViewName, parameter.Categories, new ElementParameterFilter(rule));
    }

    /// <summary>
    ///     The model categories the parameter is searched on: every filterable model category of the
    ///     document, narrowed to the parameter binding's categories when the parameter is bound to a
    ///     subset of them.
    /// </summary>
    private static List<ElementId> CandidateCategories(Document document, string parameterName)
    {
        var modelIds = document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList()
            .RemoveUnfilterableCategories()
            .ToList();

        foreach (var (definition, binding) in document.ParameterBindings.EnumerateEntries())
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

    private static bool NameEquals(Document document, ElementId id, string parameterName)
    {
        var name = ParameterNameOf(document, id);
        return name is not null && string.Equals(name, parameterName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The parameter's localized name: the definition's name when the id resolves to a
    ///     <see cref="ParameterElement" /> (shared parameters), the built-in label otherwise.
    /// </summary>
    private static string? ParameterNameOf(Document document, ElementId id)
    {
        if (id.ToElement<ParameterElement>(document) is { } parameterElement)
            return parameterElement.GetDefinition()?.Name;

        return ToBuiltInParameter(id)?.ToLabel();
    }

    /// <summary>
    ///     The value's storage type: text and integer specs map directly; a built-in parameter falls
    ///     back to <see cref="Document.get_TypeOfStorage" />. Null means a type the fill does not
    ///     write.
    /// </summary>
    private static StorageType? StorageTypeOf(Document document, ElementId id)
    {
        if (id.ToElement<ParameterElement>(document) is { } parameterElement)
        {
            var dataType = parameterElement.GetDefinition()?.GetDataType();
            if (dataType == SpecTypeId.String.Text || dataType == SpecTypeId.String.MultilineText) return StorageType.String;
            if (dataType == SpecTypeId.Int.Integer) return StorageType.Integer;
            return null;
        }

        var builtIn = ToBuiltInParameter(id);
        return builtIn.HasValue ? document.get_TypeOfStorage(builtIn.Value) : null;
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

    /// <summary>
    ///     Builds the isolation rule; returns null with a reason when the parameter's type or the
    ///     value cannot be filtered.
    /// </summary>
    private static FilterRule? BuildRule(
        ResolvedFilterParameter parameter,
        string parameterName,
        string formName,
        string filterValue,
        out string reason)
    {
        reason = string.Empty;

        var provider = new ParameterValueProvider(parameter.Id);
        FilterRule equals;
        if (parameter.StorageType == StorageType.String)
        {
            equals = new FilterStringRule(provider, new FilterStringEquals(), filterValue);
        }
        else if (parameter.StorageType == StorageType.Integer)
        {
            if (!int.TryParse(filterValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
            {
                reason = $"Имя формы «{formName}» («{filterValue}») не целое — фильтр невозможен.";
                return null;
            }

            equals = new FilterIntegerRule(provider, new FilterNumericEquals(), integer);
        }
        else
        {
            reason = $"Параметр «{parameterName}» не текстовый и не целочисленный — фильтр невозможен.";
            return null;
        }

        return new FilterInverseRule(equals);
    }
}
