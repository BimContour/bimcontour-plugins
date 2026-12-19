using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Lists the choices the assignment UI is configured from: model categories and the parameter
///     names a constant value can be written to.
/// </summary>
public sealed class FilterCatalogService
{
    /// <summary>
    ///     Перечисляет модельные категории документа как переносимые имена <c>BuiltInCategory</c>
    ///     вместе с локализованными именами для интерфейса; порядок — по отображаемому имени.
    ///     Подкатегории входят в список наравне с родительскими категориями: элементы лестниц лежат
    ///     в «Маршах» и «Площадках», и без отдельной строки их нельзя ни выбрать, ни исключить.
    ///     Категории, которых нет в документе (фантомные встроенные значения), пропускаются.
    /// </summary>
    /// <param name="document">Документ, модельные категории которого перечисляются.</param>
    /// <returns>Категории без повторов: не больше одной записи на <c>ElementId</c>.</returns>
    public IReadOnlyList<CategoryOption> ListCategories(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        // The document's own category tree is the source of truth: Settings.Categories holds the
        // top-level categories only, while elements may live in a subcategory (stairs runs and
        // landings in «Марши»/«Площадки»). Category.BuiltInCategory is not available in Revit 2022,
        // so the enum name is attached from the enum side and the document decides whether the
        // category is real — a built-in value the document does not have matches no id and is
        // skipped instead of being offered.
        var categoriesById = new Dictionary<ElementId, Category>();
        foreach (var category in CategoryTree.EnumerateAll(document)) categoriesById[category.Id] = category;

        var modelCategoryIds = CategoryTree.EnumerateModel(document)
            .Select(category => category.Id)
            .ToHashSet();

        var options = new List<CategoryOption>();
        var seenIds = new HashSet<ElementId>();
        foreach (BuiltInCategory builtInCategory in Enum.GetValues(typeof(BuiltInCategory)))
        {
            if (builtInCategory == BuiltInCategory.INVALID) continue;

            var categoryId = builtInCategory.ToElementId();
            if (!modelCategoryIds.Contains(categoryId)) continue;
            if (!categoriesById.TryGetValue(categoryId, out var category)) continue;
            if (!seenIds.Add(categoryId)) continue;

            options.Add(new CategoryOption(builtInCategory.ToString(), CategoryTree.DisplayName(category)));
        }

        return options.OrderBy(option => option.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Lists the names of writable parameters of the requested kind: non-reference parameters
    ///     (<c>StorageType != ElementId</c>) that are not read-only. Instance parameters are read from
    ///     model instances; type parameters are read from their unique types (one pass per type).
    /// </summary>
    public IReadOnlyList<string> ListAssignableParameterNames(Document document, TargetKind kind)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (kind == TargetKind.Type)
        {
            var visitedTypeIds = new HashSet<ElementId>();
            foreach (var element in document.CollectElements().Instances().ToElements())
            {
                var typeId = element.GetTypeId();
                if (typeId is null || typeId == ElementId.InvalidElementId || !visitedTypeIds.Add(typeId)) continue;

                if (typeId.ToElement<Element>(document) is { } type)
                    CollectParameterNames(type, names);
            }
        }
        else
        {
            foreach (var element in document.CollectElements().Instances().ToElements())
                CollectParameterNames(element, names);
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Resolves the target parameter on one element: the instance parameter, or the parameter of
    ///     the element's type when <paramref name="kind" /> is <see cref="TargetKind.Type" />.
    /// </summary>
    public Parameter? ResolveParameter(Document document, Element element, string name, TargetKind kind)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (string.IsNullOrWhiteSpace(name)) return null;

        if (kind == TargetKind.Instance)
        {
            // FindParameter falls back to the element type. An instance write must only take the
            // element's own parameter: writing a type parameter would change every instance.
            var parameter = element.FindParameter(name);
            return parameter?.Element is { } owner && owner.Id == element.Id ? parameter : null;
        }

        var typeId = element.GetTypeId();
        if (typeId is null || typeId == ElementId.InvalidElementId) return null;

        return typeId.ToElement<Element>(document)?.FindParameter(name);
    }

    private static void CollectParameterNames(Element element, HashSet<string> names)
    {
        foreach (var parameter in element.GetOrderedParameters())
        {
            if (parameter.Definition is null || string.IsNullOrWhiteSpace(parameter.Definition.Name)) continue;
            if (parameter.StorageType == StorageType.ElementId || parameter.IsReadOnly) continue;

            names.Add(parameter.Definition.Name);
        }
    }
}
