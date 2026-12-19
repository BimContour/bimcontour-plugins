using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.WallByFace.Core.Targets;
using BimContour.Revit.WallByFace.Models;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Lists the choices the plugin UI is configured from: model categories of the document, the wall
///     types valid for face walls, the profile types of the target profile category, levels and the
///     parameter names a filter rule may read.
/// </summary>
public sealed class DocumentCatalogService
{
    private const int ParameterNameSampleLimit = 1500;

    /// <summary>
    ///     Lists the model categories of the document as portable <c>BuiltInCategory</c> names with the
    ///     localized names for the UI, sorted by the displayed name. «Фантомные» built-in categories the
    ///     document does not have are skipped (reading their <c>CategoryType</c> throws).
    /// </summary>
    /// <param name="document">The document whose model categories are listed.</param>
    public IReadOnlyList<CategoryOption> ListCategories(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var documentCategoryIds = document.Settings.Categories
            .EnumerateValues()
            .Select(category => category.Id)
            .ToHashSet();

        var options = new List<CategoryOption>();
        var seenIds = new HashSet<ElementId>();
        foreach (BuiltInCategory builtInCategory in Enum.GetValues(typeof(BuiltInCategory)))
        {
            if (builtInCategory == BuiltInCategory.INVALID) continue;

            try
            {
                var category = builtInCategory.ToCategory(document);
                if (category is null || !documentCategoryIds.Contains(category.Id)) continue;
                if (category.CategoryType != CategoryType.Model) continue;
                if (!seenIds.Add(category.Id)) continue;

                options.Add(new CategoryOption(builtInCategory.ToString(), category.Name));
            }
            catch (Autodesk.Revit.Exceptions.InternalException)
            {
                // A phantom category: skip it, every other category of the catalog is still valid.
            }
        }

        return options
            .OrderBy(option => option.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     Lists the basic and curtain wall types of the document, sorted by name. A stacked wall type is
    ///     not listed. A curtain wall type is valid only for the side modes: the direction modes build a
    ///     face wall, which Revit accepts for basic types only, and the edge basis duplicates the type into
    ///     a profile wall. The engine validates the choice against the mode.
    /// </summary>
    public IReadOnlyList<ElementTypeOption> ListWallTypes(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var options = new List<ElementTypeOption>();
        foreach (var wallType in document.CollectElements().OfClass<WallType>().ToElements().Cast<WallType>())
        {
            if (wallType.Kind != WallKind.Basic && wallType.Kind != WallKind.Curtain) continue;

            options.Add(new ElementTypeOption(
                ElementIdCompat.ToLong(wallType.Id),
                wallType.Name,
                wallType.Kind == WallKind.Curtain));
        }

        return options.OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Lists the document types of a profile category the plugin may create — «Выступающий профиль»,
    ///     «Желоб» or «Краевой выступ», sorted by name. A document without a type of the category returns
    ///     an empty list: Revit cannot create a hosted sweep without a type.
    /// </summary>
    /// <param name="document">The document whose profile types are listed.</param>
    /// <param name="target">The profile category; a wall target has no profile types.</param>
    public IReadOnlyList<ElementTypeOption> ListProfileTypes(Document document, TargetKind target)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var options = new List<ElementTypeOption>();
        switch (target)
        {
            case TargetKind.Fascia:
                // «Выступающий профиль» is a wall sweep (category «Выступающие профили», OST_Cornices)
                // hosted on a wall; the type list is the wall-sweep type list of the document.
                foreach (var sweepType in document.CollectElements()
                             .OfCategory(BuiltInCategory.OST_Cornices)
                             .WhereElementIsElementType()
                             .ToElements()
                             .OfType<ElementType>())
                {
                    options.Add(new ElementTypeOption(ElementIdCompat.ToLong(sweepType.Id), sweepType.Name));
                }

                break;
            case TargetKind.Gutter:
                foreach (var gutterType in document.CollectElements().OfClass<GutterType>().ToElements().Cast<GutterType>())
                    options.Add(new ElementTypeOption(ElementIdCompat.ToLong(gutterType.Id), gutterType.Name));
                break;
            case TargetKind.SlabEdge:
                foreach (var slabEdgeType in document.CollectElements().OfClass<SlabEdgeType>().ToElements().Cast<SlabEdgeType>())
                    options.Add(new ElementTypeOption(ElementIdCompat.ToLong(slabEdgeType.Id), slabEdgeType.Name));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(target));
        }

        return options.OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Lists the document levels, sorted by elevation.</summary>
    public IReadOnlyList<LevelOption> ListLevels(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        return document.CollectElements()
            .OfClass<Level>()
            .ToElements()
            .Cast<Level>()
            .OrderBy(level => level.Elevation)
            .Select(level => new LevelOption(
                ElementIdCompat.ToLong(level.Id),
                level.Name,
                Math.Round(level.Elevation * 304.8, 1)))
            .ToList();
    }

    /// <summary>
    ///     Lists the parameter names a filter rule may read: the pseudo parameters the plugin knows plus
    ///     the names of the parameters found on a sample of the selected categories' elements (instance
    ///     parameters and their type parameters), sorted for the editable combo box.
    /// </summary>
    /// <param name="document">The document the elements are read from.</param>
    /// <param name="categoryKeys">The portable <c>BuiltInCategory</c> keys of the selected categories.</param>
    public IReadOnlyList<string> ListParameterNames(Document document, IReadOnlyList<string> categoryKeys)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (categoryKeys is null) throw new ArgumentNullException(nameof(categoryKeys));

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        names.Add("ИД");
        names.Add("ИД типа");
        names.Add("Имя");
        names.Add("Категория");

        var categories = ElementFilterCollector.ParseCategories(categoryKeys);
        if (categories.Count == 0) return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();

        var sampled = 0;
        var visitedTypeIds = new HashSet<ElementId>();
        foreach (var element in document.CollectElements().OfCategories(categories.ToArray()).Instances().ToElements())
        {
            if (sampled++ >= ParameterNameSampleLimit) break;

            CollectNames(element, names);

            var typeId = element.GetTypeId();
            if (typeId is null || typeId == ElementId.InvalidElementId || !visitedTypeIds.Add(typeId)) continue;
            if (typeId.ToElement<Element>(document) is { } type) CollectNames(type, names);
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void CollectNames(Element element, HashSet<string> names)
    {
        foreach (var parameter in element.GetOrderedParameters())
        {
            var name = parameter.Definition?.Name;
            if (name is null || name.Trim().Length == 0) continue;
            names.Add(name);
        }
    }

    /// <summary>Formats a numeric value for the UI hints.</summary>
    public static string FormatMillimeters(double value) =>
        value.ToString("0.#", CultureInfo.InvariantCulture);
}
