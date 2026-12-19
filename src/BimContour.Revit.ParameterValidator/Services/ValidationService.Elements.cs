using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Core.Validation;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     The per-element half of the validation pass: builds the engine snapshot of every candidate,
///     caching the type data (family, type name and the code parameter) per type. The parameter
///     values are read for the names the rules can possibly look at, not for every parameter of the
///     element — a model of 100k elements would otherwise read millions of values.
/// </summary>
public sealed partial class ValidationService
{
    private List<ElementData> ReadElements(
        Document document,
        IReadOnlyList<Element> candidates,
        ValidationSettings settings,
        ValidationRuleSet rules,
        CategoryAliasMap aliasMap,
        IProgress<(int Done, int Total, string Phase)>? progress)
    {
        var typeCache = new Dictionary<long, TypeInfo>();
        var valueNamesCache = new Dictionary<(string Code, long CategoryId), string[]>();
        var elements = new List<ElementData>(candidates.Count);
        var total = candidates.Count;
        var done = 0;
        progress?.Report((0, total, "Проверка элементов"));

        foreach (var element in candidates)
        {
            elements.Add(BuildElementData(
                document, element, settings.CodeParameterName, rules, aliasMap, typeCache, valueNamesCache));

            done++;
            if (done % ProgressStep == 0 || done == total)
                progress?.Report((done, total, "Проверка элементов"));
        }

        return elements;
    }

    private static ElementData BuildElementData(
        Document document,
        Element element,
        string codeParameterName,
        ValidationRuleSet rules,
        CategoryAliasMap aliasMap,
        Dictionary<long, TypeInfo> typeCache,
        Dictionary<(string Code, long CategoryId), string[]> valueNamesCache)
    {
        var type = ResolveTypeInfo(document, element, codeParameterName, typeCache);
        var category = element.Category;
        var ruleCategories = aliasMap.AliasesFor(category);
        var valueNames = ResolveValueNames(rules, type.Code, ruleCategories, category, valueNamesCache);

        // An element without a type (rooms, spaces, zones, topography) has no type parameter at
        // all; its code, when the category carries one, lives on the element itself.
        var code = type;
        if (!type.CodeParameterExists)
        {
            var instanceCode = ReadTypeCode(element, codeParameterName);
            if (instanceCode.Exists)
                code = new TypeInfo(type.FamilyName, type.TypeName, instanceCode.Exists, instanceCode.Value);
        }

        var values = new Dictionary<string, string?>(valueNames.Length, StringComparer.Ordinal);
        foreach (var parameterName in valueNames)
            values[parameterName] = ReadValue(element, parameterName);

        return new ElementData(
            element.UniqueId,
            ToElementIdValue(element.Id),
            element.Name,
            code.FamilyName,
            code.TypeName,
            category?.Name ?? string.Empty,
            ruleCategories,
            code.CodeParameterExists,
            code.Code,
            values);
    }

    /// <summary>
    ///     Reads the type data of one element, cached by type id: the code is a type parameter, and
    ///     the family/type names are shared by every instance of the type. An element without a type
    ///     (or an in-place family, which is its own type) carries empty family and type names.
    /// </summary>
    private static TypeInfo ResolveTypeInfo(
        Document document,
        Element element,
        string codeParameterName,
        Dictionary<long, TypeInfo> cache)
    {
        var typeId = element.GetTypeId();
        if (typeId == ElementId.InvalidElementId) return TypeInfo.Empty;

        var key = ToElementIdValue(typeId);
        if (cache.TryGetValue(key, out var cached)) return cached;

        var typeElement = typeId.ToElement(document);
        if (typeElement is null || typeElement.Id == element.Id)
        {
            cache[key] = TypeInfo.Empty;
            return TypeInfo.Empty;
        }

        var familyName = (typeElement as ElementType)?.FamilyName ?? string.Empty;
        var code = ReadTypeCode(typeElement, codeParameterName);
        var info = new TypeInfo(familyName, typeElement.Name, code.Exists, code.Value);
        cache[key] = info;
        return info;
    }

    /// <summary>
    ///     Reads the code parameter from the element: the code is a type parameter, so it is read
    ///     from the type, and only for an element without a type (rooms, spaces, zones, topography)
    ///     from the element itself. A name that resolves to a non-text parameter counts as existing
    ///     but yields no code.
    /// </summary>
    private static (bool Exists, string? Value) ReadTypeCode(Element element, string codeParameterName)
    {
        if (string.IsNullOrWhiteSpace(codeParameterName)) return (false, null);

        var parameter = element.FindParameter(codeParameterName.Trim());
        if (parameter is null) return (false, null);
        if (parameter.StorageType != StorageType.String) return (true, null);

        try
        {
            var code = parameter.AsString();
            return (true, string.IsNullOrWhiteSpace(code) ? null : code!.Trim());
        }
        catch (Exception)
        {
            return (true, null);
        }
    }

    /// <summary>
    ///     The parameter names worth reading for this element: the required parameters of the code
    ///     and the category aliases united with every parameter the table lists allowed values for.
    ///     Cached per code and category: the same pair repeats for thousands of elements.
    /// </summary>
    private static string[] ResolveValueNames(
        ValidationRuleSet rules,
        string? code,
        IReadOnlyList<string> ruleCategories,
        Category? category,
        Dictionary<(string Code, long CategoryId), string[]> cache)
    {
        var categoryId = category is null
            ? long.MinValue
            : ToElementIdValue(category.Id);
        var key = (code ?? string.Empty, categoryId);
        if (cache.TryGetValue(key, out var cached)) return cached;

        var names = new HashSet<string>(StringComparer.Ordinal);
        names.UnionWith(rules.GetRequiredParameters(code, ruleCategories));
        names.UnionWith(rules.GetCategoryRequiredParameters(ruleCategories));
        names.UnionWith(rules.ValidValues.Keys);

        var result = names.ToArray();
        cache[key] = result;
        return result;
    }

    /// <summary>
    ///     Reads one parameter value, instance first with a fallback to the type (the fluent lookup).
    ///     A missing parameter, an unset value or an unreadable one is null.
    /// </summary>
    private static string? ReadValue(Element element, string parameterName)
    {
        return FormatValue(element.FindParameter(parameterName));
    }

    /// <summary>
    ///     The value as the user sees it: text as stored, every other storage type through the
    ///     display string (numbers and lengths with the document units, yes/no as «Да»/«Нет», ids as
    ///     their text). Whitespace is trimmed; an empty value is null.
    /// </summary>
    private static string? FormatValue(Parameter? parameter)
    {
        if (parameter is null || !parameter.HasValue) return null;

        try
        {
            // An element-id parameter may render its display string as empty; the id itself is the
            // only reliable filled-check.
            if (parameter.StorageType == StorageType.ElementId)
            {
                if (parameter.AsElementId() == ElementId.InvalidElementId) return null;

                var idText = parameter.AsValueString();
                return string.IsNullOrWhiteSpace(idText) ? parameter.AsElementId().ToString() : idText!.Trim();
            }

            var text = parameter.StorageType == StorageType.String
                ? parameter.AsString()
                : parameter.AsValueString();
            return string.IsNullOrWhiteSpace(text) ? null : text!.Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     The type-level data shared by every instance of one element type.
    /// </summary>
    private sealed class TypeInfo
    {
        public static readonly TypeInfo Empty = new(string.Empty, string.Empty, false, null);

        public TypeInfo(string familyName, string typeName, bool codeParameterExists, string? code)
        {
            FamilyName = familyName;
            TypeName = typeName;
            CodeParameterExists = codeParameterExists;
            Code = code;
        }

        public string FamilyName { get; }
        public string TypeName { get; }
        public bool CodeParameterExists { get; }
        public string? Code { get; }
    }
}
