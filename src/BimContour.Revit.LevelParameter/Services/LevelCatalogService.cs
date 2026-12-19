using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Reads the document catalogs the fill is configured from: levels, parameter names, model
///     categories, the default exclusions and the candidate element set.
/// </summary>
internal sealed class LevelCatalogService
{
    /// <summary>
    ///     The datum, link and import categories that are never floor geometry: linked files, grids,
    ///     levels and imported objects (DWG/IFC). They are the defaults for the «Кроме категорий»
    ///     exclusion — pre-checked on every open unless the user unchecks one for the current run.
    /// </summary>
    private static readonly BuiltInCategory[] DefaultExcludedBuiltInCategories =
    {
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_ImportObjectStyles
    };

    /// <summary>
    ///     Lists the document's levels ordered by elevation, each with its stable unique key and name.
    /// </summary>
    public IReadOnlyList<LevelIdentity> ListLevels(Document document)
    {
        return ListOrderedLevels(document)
            .Select(level => new LevelIdentity(level.UniqueId, level.Name))
            .ToList();
    }

    /// <summary>
    ///     Lists the names of parameters available in the document: shared/project parameters from the
    ///     bindings plus instance/built-in parameters gathered from model instances.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var definition in document.ParameterBindings.EnumerateKeys())
        {
            // Some binding entries carry no definition; skip them.
            if (definition is null || string.IsNullOrWhiteSpace(definition.Name)) continue;

            names.Add(definition.Name);
        }

        foreach (var element in ResolveCandidates(document, LevelScope.AllInProject))
        {
            foreach (var parameter in element.GetOrderedParameters())
            {
                if (parameter.Definition is null || string.IsNullOrWhiteSpace(parameter.Definition.Name)) continue;

                names.Add(parameter.Definition.Name);
            }
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     Lists the model categories that have at least one element in the document — the choices for
    ///     the «Кроме категорий» exclusion — ordered by name. One pass over the candidate set instead
    ///     of a query per category, so opening the window never scans the model once per category.
    /// </summary>
    public IReadOnlyList<CategoryIdentity> ListCandidateCategories(Document document)
    {
        var presentIds = new HashSet<long>();
        foreach (var element in ResolveCandidates(document, LevelScope.AllInProject))
        {
            if (element.Category is not null) presentIds.Add(element.Category.Id.ToLong());
        }

        return document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model && presentIds.Contains(category.Id.ToLong()))
            .Select(category => new CategoryIdentity(category.Id.ToLong(), category.Name))
            .OrderBy(identity => identity.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     Element ids of the document's built-in noise categories (linked files, grids, levels,
    ///     imported objects) — the default state of the «Кроме категорий» list.
    /// </summary>
    public IReadOnlyList<long> ListDefaultExcludedCategoryIds(Document document)
    {
        return DefaultExcludedBuiltInCategories
            .Select(builtInCategory => builtInCategory.ToCategory(document))
            .Where(category => category is not null)
            .Select(category => category!.Id.ToLong())
            .ToList();
    }

    /// <summary>
    ///     The document's levels ascending by elevation.
    /// </summary>
    public IReadOnlyList<Level> ListOrderedLevels(Document document)
    {
        return document.CollectElements()
            .OfClass<Level>()
            .ToElements()
            .Cast<Level>()
            .OrderBy(level => level.Elevation)
            .ToList();
    }

    /// <summary>
    ///     The document's levels prepared for the geometric assignment: each level's datum and stable
    ///     key, ascending by datum.
    /// </summary>
    /// <remarks>
    ///     The datum is <see cref="Level.ProjectElevation" /> — the elevation relative to the internal
    ///     origin, the coordinate space element bounding boxes are read in. <see cref="Level.Elevation" />
    ///     is a project coordinate measured from the project base point, so a file whose base point
    ///     sits on a floor datum (the model's zero) makes the two spaces differ by the base point's
    ///     elevation: bands built from <see cref="Level.Elevation" /> would shift every element by that
    ///     amount, and the fill would hand each element the level above its own.
    /// </remarks>
    public IReadOnlyList<LevelElevation> ListLevelBands(Document document)
    {
        return ListOrderedLevels(document)
            .Select(level => new LevelElevation(level.UniqueId, level.ProjectElevation))
            .ToList();
    }

    /// <summary>
    ///     Every instance of a model category, either in the whole project or only the ones visible in
    ///     the active view. Non-model elements (views, grids, annotations, materials, graphics styles
    ///     and the like) are never candidates — they carry no floor geometry and would only flood the
    ///     results with meaningless rows. The element's level association does not restrict the set:
    ///     the level each element receives its value from is determined in
    ///     <see cref="LevelFillApplier.ApplyElement" /> — rooms by their association, everything else
    ///     geometrically.
    /// </summary>
    public IEnumerable<Element> ResolveCandidates(Document document, LevelScope scope)
    {
        var modelCategoryIds = document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList();

        if (modelCategoryIds.Count == 0) return Array.Empty<Element>();

        var collector = scope == LevelScope.ActiveView
            ? document.CollectElements(document.ActiveView.Id)
            : document.CollectElements();

        return collector
            .WherePasses(new ElementMulticategoryFilter(modelCategoryIds))
            .Instances()
            .ToElements();
    }
}
