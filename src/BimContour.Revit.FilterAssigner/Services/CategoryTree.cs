using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Flattens the document's category tree. <c>Document.Settings.Categories</c> holds the top-level
///     categories only, while a part of the model's elements lives in a subcategory: stairs runs and
///     landings are the «Марши» and «Площадки» subcategories of «Лестницы», railings are split into
///     the baluster, rail and handrail subcategories. A category set built from top-level ids drops
///     those elements silently, so every set that selects or skips elements is read through this
///     helper.
/// </summary>
internal static class CategoryTree
{
    /// <summary>The document's model categories with every their subcategory, depth-first.</summary>
    public static List<Category> EnumerateModel(Document document)
    {
        var categories = new List<Category>();
        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            if (category.CategoryType != CategoryType.Model) continue;
            AddWithSubcategories(category, categories);
        }

        return categories;
    }

    /// <summary>Every category the document has, top-level category and subcategory alike.</summary>
    public static List<Category> EnumerateAll(Document document)
    {
        var categories = new List<Category>();
        foreach (var category in document.Settings.Categories.EnumerateValues())
            AddWithSubcategories(category, categories);

        return categories;
    }

    /// <summary>
    ///     Expands the ids to themselves plus the subcategories of the document categories they name:
    ///     selecting or excluding «Лестницы» covers «Марши» and «Площадки» too, the way the category
    ///     tree behaves in Revit itself. An id the document does not have stays as it is — the filter
    ///     then matches no element, so an absent category keeps matching nothing instead of throwing.
    /// </summary>
    public static List<ElementId> ExpandToSubcategories(Document document, IReadOnlyList<ElementId> categoryIds)
    {
        if (categoryIds.Count == 0) return new List<ElementId>();

        var categoriesById = EnumerateAll(document).ToDictionary(category => category.Id);

        var expanded = new List<ElementId>();
        var seen = new HashSet<ElementId>();
        foreach (var categoryId in categoryIds)
        {
            if (categoriesById.TryGetValue(categoryId, out var category))
                AddIds(category, expanded, seen);
            else if (seen.Add(categoryId))
                expanded.Add(categoryId);
        }

        return expanded;
    }

    /// <summary>
    ///     The display name of a category: the plain name for a top-level category, the parent-qualified
    ///     one («Лестницы: Марши») for a subcategory, so a flat list does not show an unexplained extra
    ///     row that looks like another category.
    /// </summary>
    public static string DisplayName(Category category)
    {
        return category.Parent is { } parent
            ? $"{parent.Name}: {category.Name}"
            : category.Name;
    }

    private static void AddWithSubcategories(Category category, List<Category> sink)
    {
        sink.Add(category);

        var subcategories = category.SubCategories;
        if (subcategories is null) return;
        foreach (Category subcategory in subcategories) AddWithSubcategories(subcategory, sink);
    }

    private static void AddIds(Category category, List<ElementId> sink, HashSet<ElementId> seen)
    {
        if (seen.Add(category.Id)) sink.Add(category.Id);

        var subcategories = category.SubCategories;
        if (subcategories is null) return;
        foreach (Category subcategory in subcategories) AddIds(subcategory, sink, seen);
    }
}
