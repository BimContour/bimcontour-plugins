using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.Ui.Core.Conversion;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Builds the <see cref="ParameterFilterElement" /> of a check view: the level parameter resolved
///     among the parameters Revit can filter on, and the isolation rule «parameter differs from the
///     level's value», which — combined with the filter's hidden visibility — leaves only the level's
///     elements visible in the view. Text, integer and numeric parameters are supported: the numeric
///     value is converted through the converter the fill writes with, so the filter compares exactly
///     the value the fill stored (unit conversions included).
/// </summary>
internal static class CheckViewFilterBuilder
{
    /// <summary>
    ///     The tolerance of the numeric equality rule, in internal units: below the precision of the
    ///     values the levels are configured with (millimetres, plain numbers).
    /// </summary>
    private const double NumericEqualsTolerance = 1e-6;

    private static readonly ParameterValueConverter Converter = new();

    /// <summary>
    ///     The level parameter resolved for filtering: its provider id (usable in a
    ///     <see cref="ParameterValueProvider" /> for shared and built-in parameters), its storage type
    ///     and the model categories the parameter can filter on.
    /// </summary>
    internal sealed class ResolvedFilterParameter
    {
        public required ElementId Id { get; init; }

        /// <summary>The value's storage type; null when the filter cannot compare this type.</summary>
        public required StorageType? StorageType { get; init; }

        public required List<ElementId> Categories { get; init; }

        /// <summary>
        ///     The parameter of a model element of the filtered categories: it carries the storage type
        ///     and the display units the fill writes with. <see langword="null" /> when no element
        ///     carries the parameter — the storage type then comes from the definition and a numeric
        ///     value is read through the document units.
        /// </summary>
        public Parameter? Sample { get; init; }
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
            var filterable = ParameterFilterUtilities.GetFilterableParametersInCommon(document, new List<ElementId> { categoryId });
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

        var sample = FindSampleParameter(document, filterableCategories, parameterName);
        return new ResolvedFilterParameter
        {
            Id = id,
            StorageType = sample?.StorageType ?? StorageTypeOf(document, id),
            Categories = filterableCategories,
            Sample = sample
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
        out string reason) =>
        Build(document, parameterName, parameter, row.ViewName, row.LevelName, row.FilterValue, out reason);

    /// <summary>
    ///     Builds the filter of a level view: the same isolation rule as a check view, named after the
    ///     level view.
    /// </summary>
    public static ParameterFilterElement? Build(
        Document document,
        string parameterName,
        ResolvedFilterParameter parameter,
        LevelViewPlanRow row,
        out string reason) =>
        Build(document, parameterName, parameter, row.ViewName, row.LevelName, row.FilterValue, out reason);

    private static ParameterFilterElement? Build(
        Document document,
        string parameterName,
        ResolvedFilterParameter parameter,
        string viewName,
        string levelName,
        string filterValue,
        out string reason)
    {
        reason = string.Empty;

        var rule = BuildRule(document, parameter, parameterName, levelName, filterValue, out reason);
        if (rule is null) return null;

        // The ElementFilter-based overload is the one shared by all supported Revit versions.
        return ParameterFilterElement.Create(document, viewName, parameter.Categories, new ElementParameterFilter(rule));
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

    /// <summary>
    ///     The parameter of the first model element that carries the name, searched along the
    ///     filterable categories. The fill writes through the same parameter object kind, so its
    ///     storage type and display units are the fill's.
    /// </summary>
    private static Parameter? FindSampleParameter(
        Document document,
        IReadOnlyList<ElementId> categoryIds,
        string parameterName)
    {
        foreach (var categoryId in categoryIds)
        {
            Element? element;
            try
            {
                element = new FilteredElementCollector(document)
                    .OfCategoryId(categoryId)
                    .WhereElementIsNotElementType()
                    .FirstElement();
            }
            catch (Exception)
            {
                // A category the collector cannot query holds no sample; the search continues.
                continue;
            }

            if (element?.LookupParameter(parameterName) is { } parameter) return parameter;
        }

        return null;
    }

    private static bool NameEquals(Document document, ElementId id, string parameterName)
    {
        var name = ParameterNameOf(document, id);
        return name is not null && string.Equals(name, parameterName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The parameter's localized name: the definition's name when the id resolves to a
    ///     <see cref="ParameterElement" /> (shared parameters), the built-in label otherwise.
    ///     Built-in ids are negative: on Revit 2022–2023 a negative id passed to
    ///     <see cref="Document.GetElement" /> throws instead of returning null.
    /// </summary>
    private static string? ParameterNameOf(Document document, ElementId id)
    {
        if (id.ToLong() > 0 && id.ToElement<ParameterElement>(document) is { } parameterElement)
            return parameterElement.GetDefinition()?.Name;

        return ToBuiltInParameter(id)?.ToLabel();
    }

    /// <summary>
    ///     The value's storage type: text and integer specs map directly, the Number and measurable
    ///     specs are stored as a double, a built-in parameter falls back to
    ///     <see cref="Document.get_TypeOfStorage" />. Null means a type the filter does not compare.
    /// </summary>
    private static StorageType? StorageTypeOf(Document document, ElementId id)
    {
        if (id.ToLong() > 0 && id.ToElement<ParameterElement>(document) is { } parameterElement)
        {
            var dataType = parameterElement.GetDefinition()?.GetDataType();
            if (dataType == SpecTypeId.String.Text || dataType == SpecTypeId.String.MultilineText) return StorageType.String;
            if (dataType == SpecTypeId.Int.Integer || dataType == SpecTypeId.Boolean.YesNo) return StorageType.Integer;
            if (dataType is not null && UnitUtils.IsMeasurableSpec(dataType)) return StorageType.Double;
            return null;
        }

        var builtIn = ToBuiltInParameter(id);
        return builtIn.HasValue ? document.get_TypeOfStorage(builtIn.Value) : null;
    }

    /// <summary>
    ///     The parameter's data type, used to read a numeric value in the document units. Built-in
    ///     parameters have no resolvable definition and report none.
    /// </summary>
    private static ForgeTypeId? DataTypeOf(Document document, ElementId id) =>
        id.ToLong() > 0 && id.ToElement<ParameterElement>(document) is { } parameterElement
            ? parameterElement.GetDefinition()?.GetDataType()
            : null;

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
        Document document,
        ResolvedFilterParameter parameter,
        string parameterName,
        string levelName,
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
            if (!NumericTextParser.TryParseInteger(filterValue, out var integer))
            {
                reason = $"Значение уровня «{levelName}» («{filterValue}») не целое — фильтр невозможен.";
                return null;
            }

            equals = new FilterIntegerRule(provider, new FilterNumericEquals(), integer);
        }
        else if (parameter.StorageType == StorageType.Double)
        {
            if (!TryConvertDouble(document, parameter, levelName, filterValue, out var number, out reason)) return null;
            equals = new FilterDoubleRule(provider, new FilterNumericEquals(), number, NumericEqualsTolerance);
        }
        else
        {
            reason = $"Параметр «{parameterName}» не текстовый, не целочисленный и не числовой — фильтр невозможен.";
            return null;
        }

        return new FilterInverseRule(equals);
    }

    /// <summary>
    ///     Converts the level's value into the numeric value the filter compares with: through the
    ///     fill's own converter when a sample parameter is available, otherwise through the
    ///     definition's spec and the document units; a plain number without a unit is taken as the
    ///     stored value.
    /// </summary>
    private static bool TryConvertDouble(
        Document document,
        ResolvedFilterParameter parameter,
        string levelName,
        string filterValue,
        out double value,
        out string reason)
    {
        value = 0.0;
        reason = string.Empty;

        if (parameter.Sample is not null)
        {
            var conversion = Converter.ConvertConstant(filterValue, parameter.Sample);
            if (conversion.Kind == WriteKind.TypedValue && conversion.Value is double typed)
            {
                value = typed;
                return true;
            }
        }
        else if (TryParseInDocumentUnits(document, DataTypeOf(document, parameter.Id), filterValue, out value))
        {
            return true;
        }

        if (NumericTextParser.TryParseNumber(filterValue, out var number, out var suffix) && suffix.Length == 0)
        {
            value = number;
            return true;
        }

        reason = $"Значение уровня «{levelName}» («{filterValue}») не число — фильтр невозможен.";
        return false;
    }

    /// <summary>
    ///     Reads the text as a value of the given spec in the document units: the unit-aware parse
    ///     first («2.1 м»), then a bare number in the spec's display unit.
    /// </summary>
    private static bool TryParseInDocumentUnits(Document document, ForgeTypeId? dataType, string filterValue, out double value)
    {
        value = 0.0;
        if (dataType is null || string.IsNullOrEmpty(dataType.TypeId)) return false;

        var units = document.GetUnits();
        if (UnitUtils.IsMeasurableSpec(dataType))
        {
            try
            {
                if (UnitFormatUtils.TryParse(units, dataType, filterValue, out value)) return true;
            }
            catch (Exception)
            {
                // A spec the document units cannot parse falls through to the plain number below.
            }
        }

        if (!NumericTextParser.TryParseNumber(filterValue, out var number, out var suffix) || suffix.Length > 0) return false;

        try
        {
            var unitTypeId = units.GetFormatOptions(dataType).GetUnitTypeId();
            value = unitTypeId is not null && !string.IsNullOrEmpty(unitTypeId.TypeId)
                ? UnitUtils.ConvertToInternalUnits(number, unitTypeId)
                : number;
            return true;
        }
        catch (Exception)
        {
            value = number;
            return true;
        }
    }
}
