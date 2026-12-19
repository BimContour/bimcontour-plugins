using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     Resolves the category names of the classifier table («Стены», «Несущие колонны», …) into model
///     categories of the document. A name matches the Russian alias list of the table, the
///     localized label of the current Revit session or the internal English name — exactly, or by
///     word set («Каркас несущий» ↔ «Несущий каркас») when exactly one category matches. A name
///     whose own category does not exist in the document falls back to its
///     <see cref="FallbackAliases" /> set. The validation maps the found ids back to the table
///     aliases through <see cref="CategoryAliasMap" />.
/// </summary>
public sealed class CategoryResolver
{
    /// <summary>
    ///     The category names of the classifier table that do not equal their Revit labels, mapped to their
    ///     built-in categories. The rest resolves through the session labels.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, BuiltInCategory> RussianAliases =
        new Dictionary<string, BuiltInCategory>(StringComparer.OrdinalIgnoreCase)
        {
            ["Стены"] = BuiltInCategory.OST_Walls,
            ["Несущие колонны"] = BuiltInCategory.OST_StructuralColumns,
            ["Каркас несущий"] = BuiltInCategory.OST_StructuralFraming,
            ["Перекрытия"] = BuiltInCategory.OST_Floors,
            ["Крыши"] = BuiltInCategory.OST_Roofs,
            ["Кровля"] = BuiltInCategory.OST_Roofs,
            ["Фундамент несущей конструкции"] = BuiltInCategory.OST_StructuralFoundation,
            ["Лестницы"] = BuiltInCategory.OST_Stairs,
            ["Топоповерхность"] = BuiltInCategory.OST_Topography,
            ["Двери"] = BuiltInCategory.OST_Doors,
            ["Окна"] = BuiltInCategory.OST_Windows,
            ["Витражи"] = BuiltInCategory.OST_Curtain_Systems,
            ["Импосты витража"] = BuiltInCategory.OST_CurtainWallMullions,
            ["Панели витража"] = BuiltInCategory.OST_CurtainWallPanels,
            ["Помещения"] = BuiltInCategory.OST_Rooms,
            ["Ограждение"] = BuiltInCategory.OST_StairsRailing,
            // «Выступающие профили» (fascia) is a SUBCATEGORY of walls, not a model category of its
            // own: the document's category set contains no fascia id, and the elements carry the
            // Walls category. The alias maps to walls, so the row's rules unite with «Стены».
            ["Выступающие профили"] = BuiltInCategory.OST_Walls
        };

    /// <summary>
    ///     The table category names whose built-in category may not exist in the document, with the
    ///     categories the name falls back to. «Витражи» maps to Curtain Systems; a model built
    ///     without curtain systems carries its glazing in «Панели витража» and «Импосты витража».
    /// </summary>
    private static readonly IReadOnlyDictionary<string, BuiltInCategory[]> FallbackAliases =
        new Dictionary<string, BuiltInCategory[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Витражи"] = new[] { BuiltInCategory.OST_CurtainWallPanels, BuiltInCategory.OST_CurtainWallMullions }
        };

    /// <summary>
    ///     Resolves the category names into category ids.
    /// </summary>
    /// <param name="document">The document whose categories are resolved against.</param>
    /// <param name="categoryNames">The «Категория Revit» names from the table.</param>
    /// <returns>The resolved ids, the fallback id sets and the names that matched no category.</returns>
    public CategoryResolution Resolve(Document document, IReadOnlyList<string> categoryNames)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (categoryNames is null) throw new ArgumentNullException(nameof(categoryNames));

        var byExact = new Dictionary<string, BuiltInCategory>(StringComparer.OrdinalIgnoreCase);
        var byWordSet = new Dictionary<string, List<BuiltInCategory>>(StringComparer.Ordinal);

        foreach (var alias in RussianAliases)
            RegisterExact(byExact, alias.Key, alias.Value);

        foreach (BuiltInCategory builtInCategory in Enum.GetValues(typeof(BuiltInCategory)))
        {
            if (builtInCategory == BuiltInCategory.INVALID) continue;

            // A handful of enum values (OST_HostTemplate, OST_MassFaceSplitter, OST_MassCutter,
            // OST_ZoningEnvelope) resolve to an invalid Category in project documents; reading
            // its properties throws InternalException. Such entries are skipped.
            Category? category;
            try
            {
                category = builtInCategory.ToCategory(document);
                if (category is not null && category.CategoryType != CategoryType.Model) continue;
            }
            catch (Autodesk.Revit.Exceptions.InternalException)
            {
                continue;
            }

            if (category is null) continue;

            // Category.Name is localized too, so the English invariant name is derived from the
            // enum member: OST_StructuralFraming -> «Structural Framing».
            RegisterExact(byExact, EnglishName(builtInCategory), builtInCategory);
            RegisterExact(byExact, category.Name, builtInCategory);
            var label = LabelUtils.GetLabelFor(builtInCategory);
            RegisterExact(byExact, label, builtInCategory);
            RegisterWordSet(byWordSet, label, builtInCategory);
        }

        // ToCategory constructs the Category object even for a built-in category the document does
        // not have (its private constructor takes the document pointer, not the document's category
        // set). Such a phantom category cannot be trusted, so the document's own category ids
        // decide whether a resolution is real.
        var documentCategoryIds = document.Settings.Categories
            .EnumerateValues()
            .Select(category => category.Id)
            .ToHashSet();

        var idsByName = new Dictionary<string, ElementId>(StringComparer.OrdinalIgnoreCase);
        var fallbackIdsByName = new Dictionary<string, IReadOnlyList<ElementId>>(StringComparer.OrdinalIgnoreCase);
        var unresolvedNames = new List<string>();

        foreach (var name in categoryNames)
        {
            var builtInCategory = Resolve(name, byExact, byWordSet);
            var category = builtInCategory?.ToCategory(document);
            if (category is not null && documentCategoryIds.Contains(category.Id))
            {
                idsByName[name] = category.Id;
                continue;
            }

            if (FallbackAliases.TryGetValue(name, out var fallbackBuiltInCategories))
            {
                var fallbackIds = fallbackBuiltInCategories
                    .Select(fallback => fallback.ToCategory(document))
                    .Where(candidate => candidate is not null && documentCategoryIds.Contains(candidate.Id))
                    .Select(candidate => candidate!.Id)
                    .Distinct()
                    .ToList();
                if (fallbackIds.Count > 0)
                {
                    fallbackIdsByName[name] = fallbackIds;
                    continue;
                }
            }

            unresolvedNames.Add(name);
        }

        return new CategoryResolution(idsByName, fallbackIdsByName, unresolvedNames);
    }

    private static string EnglishName(BuiltInCategory builtInCategory)
        => builtInCategory.ToString().Substring("OST_".Length).Replace('_', ' ');

    private static BuiltInCategory? Resolve(
        string name,
        IReadOnlyDictionary<string, BuiltInCategory> byExact,
        IReadOnlyDictionary<string, List<BuiltInCategory>> byWordSet)
    {
        if (byExact.TryGetValue(name.Trim(), out var exact)) return exact;

        var key = WordSetKey(name);
        if (key.Length == 0) return null;

        var candidates = byWordSet.TryGetValue(key, out var list) ? list : null;
        return candidates?.Count == 1 ? candidates[0] : null;
    }

    private static void RegisterExact(IDictionary<string, BuiltInCategory> index, string label, BuiltInCategory builtInCategory)
    {
        if (string.IsNullOrWhiteSpace(label)) return;
        index[label.Trim()] = builtInCategory;
    }

    private static void RegisterWordSet(IDictionary<string, List<BuiltInCategory>> index, string label, BuiltInCategory builtInCategory)
    {
        var key = WordSetKey(label);
        if (key.Length == 0) return;

        if (!index.TryGetValue(key, out var list))
        {
            list = new List<BuiltInCategory>();
            index.Add(key, list);
        }

        if (!list.Contains(builtInCategory)) list.Add(builtInCategory);
    }

    private static string WordSetKey(string label)
        => string.Join(" ", label
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.ToLowerInvariant())
            .OrderBy(word => word, StringComparer.Ordinal));
}
