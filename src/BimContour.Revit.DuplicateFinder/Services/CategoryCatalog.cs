namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     The document's category catalog: the model categories the check can scan, the recommended ones
///     and the resolution of the persisted <c>BuiltInCategory</c> names to the document ids. The plugin
///     persists names, never ids: ids are document-local.
/// </summary>
public sealed class CategoryCatalog
{
    /// <summary>
    ///     The service categories the check never offers: linked files, grids, levels and imported
    ///     objects. Their elements are not part of the quantity schedules.
    /// </summary>
    private static readonly BuiltInCategory[] NoiseCategories =
    [
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_ImportObjectStyles
    ];

    /// <summary>
    ///     Lists the model categories that have instances in the document, without the service
    ///     categories, sorted by the localized name. <see cref="CategoryOption.IsRecommended" /> marks
    ///     the categories with material quantities — the ones a quantity schedule counts.
    /// </summary>
    /// <param name="document">The document whose categories are listed.</param>
    public IReadOnlyList<CategoryOption> ListCategories(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var modelCategories = ReadModelCategories(document, out var documentCategoryIds);
        var noiseCategoryIds = ReadNoiseCategoryIds(document, documentCategoryIds);
        var presentCategoryIds = ReadPresentCategoryIds(document, modelCategories, noiseCategoryIds);
        var builtInNames = ReadBuiltInNames(document, documentCategoryIds);

        var options = new List<CategoryOption>();
        foreach (var category in modelCategories)
        {
            if (noiseCategoryIds.Contains(category.Id)) continue;
            if (!presentCategoryIds.Contains(category.Id)) continue;
            if (!builtInNames.TryGetValue(category.Id, out var builtInName)) continue;

            options.Add(new CategoryOption(builtInName, category.Name, IsRecommended(category)));
        }

        options.Sort((left, right) =>
            string.Compare(left.DisplayName, right.DisplayName, StringComparison.OrdinalIgnoreCase));

        return options;
    }

    /// <summary>
    ///     The <c>BuiltInCategory</c> names of the recommended categories: model categories with
    ///     material quantities, sorted by the localized name. The window ticks them on the first run,
    ///     before the user has chosen the categories.
    /// </summary>
    /// <param name="document">The document whose categories are listed.</param>
    public IReadOnlyList<string> RecommendedCategoryNames(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var names = new List<string>();
        foreach (var option in ListCategories(document))
        {
            if (option.IsRecommended) names.Add(option.BuiltInName);
        }

        return names;
    }

    /// <summary>
    ///     Resolves the persisted <c>BuiltInCategory</c> names to the document category ids, in the
    ///     order of the input. An unknown name, a blank name and a built-in category the document does
    ///     not have are skipped; duplicate ids are returned once.
    /// </summary>
    /// <param name="document">The document the ids are resolved in.</param>
    /// <param name="names">The <c>BuiltInCategory</c> names to resolve.</param>
    public IReadOnlyList<ElementId> ResolveCategoryIds(Document document, IReadOnlyList<string> names)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (names is null || names.Count == 0) return Array.Empty<ElementId>();

        var documentCategoryIds = ReadDocumentCategoryIds(document);
        var ids = new List<ElementId>();
        var seenIds = new HashSet<ElementId>();
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!Enum.TryParse<BuiltInCategory>(name.Trim(), ignoreCase: true, out var builtInCategory)) continue;
            if (builtInCategory == BuiltInCategory.INVALID) continue;
            if (!Enum.IsDefined(typeof(BuiltInCategory), builtInCategory)) continue;

            var category = ResolveCategory(document, builtInCategory);
            if (category is null) continue;
            if (!documentCategoryIds.Contains(category.Id)) continue;
            if (!seenIds.Add(category.Id)) continue;

            ids.Add(category.Id);
        }

        return ids;
    }

    /// <summary>
    ///     The ids of the document's own categories. A category the document does not have cannot be
    ///     resolved to one of them, which is how a phantom built-in category is recognized.
    /// </summary>
    private static HashSet<ElementId> ReadDocumentCategoryIds(Document document)
    {
        var ids = new HashSet<ElementId>();
        foreach (var category in document.Settings.Categories.EnumerateValues())
            ids.Add(category.Id);

        return ids;
    }

    /// <summary>
    ///     The model categories of the document with a usable name; the document's category ids are
    ///     returned through <paramref name="documentCategoryIds" /> in the same pass.
    /// </summary>
    private static List<Category> ReadModelCategories(Document document, out HashSet<ElementId> documentCategoryIds)
    {
        var categories = new List<Category>();
        documentCategoryIds = new HashSet<ElementId>();
        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            documentCategoryIds.Add(category.Id);

            try
            {
                if (category.CategoryType != CategoryType.Model) continue;
                if (string.IsNullOrWhiteSpace(category.Name)) continue;

                categories.Add(category);
            }
            catch (Autodesk.Revit.Exceptions.InternalException)
            {
                // A category whose type cannot be read is not offered by the check.
            }
        }

        return categories;
    }

    /// <summary>
    ///     The document ids of the service categories. A category the document does not have resolves to
    ///     a phantom, whose id is not one of the document's own categories, so it adds no id.
    /// </summary>
    private static HashSet<ElementId> ReadNoiseCategoryIds(
        Document document,
        IReadOnlyCollection<ElementId> documentCategoryIds)
    {
        var ids = new HashSet<ElementId>();
        foreach (var builtInCategory in NoiseCategories)
        {
            var category = ResolveCategory(document, builtInCategory);
            if (category is null) continue;
            if (!documentCategoryIds.Contains(category.Id)) continue;

            ids.Add(category.Id);
        }

        return ids;
    }

    /// <summary>
    ///     The categories that have at least one instance in the document. One collector pass over all
    ///     model categories marks every present category at once; a per-category element count would
    ///     walk the document once per category.
    /// </summary>
    private static HashSet<ElementId> ReadPresentCategoryIds(
        Document document,
        IReadOnlyCollection<Category> modelCategories,
        IReadOnlyCollection<ElementId> noiseCategoryIds)
    {
        var present = new HashSet<ElementId>();
        var scanIds = new List<ElementId>(modelCategories.Count);
        foreach (var category in modelCategories)
        {
            if (noiseCategoryIds.Contains(category.Id)) continue;

            scanIds.Add(category.Id);
        }

        if (scanIds.Count == 0) return present;

        foreach (var element in document.CollectElements()
                     .WherePasses(new ElementMulticategoryFilter(scanIds))
                     .Instances()
                     .ToElements())
        {
            try
            {
                var categoryId = element.Category?.Id;
                if (categoryId is not null) present.Add(categoryId);
            }
            catch (Exception)
            {
                // An element with an unreadable category does not mark its category present.
            }
        }

        return present;
    }

    /// <summary>
    ///     The <c>BuiltInCategory</c> name of every category the document has. The mapping is built from
    ///     the enum side: <c>Category.BuiltInCategory</c> is not available in Revit 2022.
    /// </summary>
    private static Dictionary<ElementId, string> ReadBuiltInNames(
        Document document,
        IReadOnlyCollection<ElementId> documentCategoryIds)
    {
        var names = new Dictionary<ElementId, string>();
        foreach (BuiltInCategory builtInCategory in Enum.GetValues(typeof(BuiltInCategory)))
        {
            if (builtInCategory == BuiltInCategory.INVALID) continue;

            try
            {
                var category = builtInCategory.ToCategory(document);
                if (category is null) continue;
                if (!documentCategoryIds.Contains(category.Id)) continue;
                if (names.ContainsKey(category.Id)) continue;

                names.Add(category.Id, builtInCategory.ToString());
            }
            catch (Autodesk.Revit.Exceptions.InternalException)
            {
                // A phantom built-in category: skip it, every other category of the catalog is valid.
            }
        }

        return names;
    }

    /// <summary>
    ///     The category of a built-in value, or <see langword="null" /> when the document does not have
    ///     it. <c>ToCategory</c> constructs a phantom category even for a built-in category the document
    ///     does not have; reading its properties throws <c>InternalException</c>.
    /// </summary>
    private static Category? ResolveCategory(Document document, BuiltInCategory builtInCategory)
    {
        try
        {
            return builtInCategory.ToCategory(document);
        }
        catch (Autodesk.Revit.Exceptions.InternalException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Whether the category is recommended by default: its elements have material quantities, so the
    ///     quantity schedules count them. A category that cannot be read is not recommended.
    /// </summary>
    private static bool IsRecommended(Category category)
    {
        try
        {
            return category.HasMaterialQuantities;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
