using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Builds the AI-facing snapshot of the document's element types in one pass on the Revit thread.
///     The code is written into a type parameter, so the type is the collected unit: one descriptor per
///     type (its first instance, with the spatial context), the list of its instances and the counts of
///     the elements left out. Types whose code parameter cannot be written are not collected at all.
///     The element fields are read in <c>ElementSnapshotService.Descriptors.cs</c>.
/// </summary>
public sealed partial class ElementSnapshotService
{
    // Datum, link and import categories are never classified geometry; the same defaults are
    // used by the LevelParameter module's «Кроме категорий» exclusion.
    private const int MaxLoggedSkips = 3;

    private static readonly BuiltInCategory[] DefaultExcludedBuiltInCategories =
    {
        BuiltInCategory.OST_RvtLinks, BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels, BuiltInCategory.OST_ImportObjectStyles
    };

    private readonly ILogger<ElementSnapshotService> _logger;

    public ElementSnapshotService(ILogger<ElementSnapshotService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Collects every instance of the document's model categories, except the default
    ///     exclusions and the categories the user excluded from the AI, groups them by type and keeps
    ///     one entry per type. Types without a writable code parameter are left out: the assignment and
    ///     the write plan are type-based, so such a type could never receive a code.
    /// </summary>
    /// <param name="document">The document to read; the caller guarantees the Revit thread.</param>
    /// <param name="parameterName">The type parameter whose current code is recorded.</param>
    /// <param name="excludedCategories">
    ///     The <c>BuiltInCategory</c> names the user excluded: their elements are not part of the AI
    ///     snapshot. The plugin marks them with the stub code separately (see
    ///     <see cref="ExcludedCategoryService" />).
    /// </param>
    public ElementSnapshot Build(
        Document document,
        string parameterName,
        IReadOnlyList<string>? excludedCategories = null)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        var modelCategoryIds = ResolveModelCategoryIds(document);
        var excludedIdValues = new HashSet<long>(
            ExcludedCategoryNames.ResolveCategoryIds(document, excludedCategories)
                .Select(id => id.ToLong()));
        if (excludedIdValues.Count > 0)
            modelCategoryIds = modelCategoryIds
                .Where(id => !excludedIdValues.Contains(id.ToLong()))
                .ToList();

        if (modelCategoryIds.Count == 0)
            return new ElementSnapshot(Array.Empty<ElementTypeSnapshot>(), 0, 0);

        var elements = document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(modelCategoryIds))
            .Instances()
            .ToElements()
            .ToList();

        return BuildTypes(document, elements, parameterName ?? string.Empty);
    }

    /// <summary>
    ///     Groups the collected instances by type. Only the first instance of a type is read in full —
    ///     it is the descriptor sent to the AI and the row the table shows — while the rest contribute
    ///     their ids to the type's instance list. That keeps the collection cost proportional to the
    ///     number of types, not to the number of elements.
    /// </summary>
    private ElementSnapshot BuildTypes(
        Document document,
        IReadOnlyList<Element> elements,
        string parameterName)
    {
        var types = new Dictionary<long, TypeInfo?>();
        var materialNames = new Dictionary<long, string?>();
        var levels = new Dictionary<long, LevelInfo?>();
        var byTypeId = new Dictionary<string, (int Index, List<long> InstanceIds)>(StringComparer.Ordinal);
        var excludedByTypeId = new Dictionary<string, ExcludedTypeSnapshot>(StringComparer.Ordinal);
        var snapshots = new List<ElementTypeSnapshot>(elements.Count);
        var excludedTypes = new List<ExcludedTypeSnapshot>();
        var filterByParameter = !string.IsNullOrWhiteSpace(parameterName);
        var skipped = 0;
        var missingParameter = 0;

        foreach (var element in elements)
        {
            try
            {
                var type = ResolveTypeInfo(document, element, parameterName, types);
                if (type is null || type.ElementId == 0)
                {
                    LogSkipped(element, null, ++skipped);
                    continue;
                }

                // A type without a writable code parameter can never receive a code: collecting its
                // elements would only produce rows that fail the write.
                if (filterByParameter && !type.HasCodeParameter)
                {
                    missingParameter++;
                    continue;
                }

                var elementId = element.Id.ToLong();
                if (byTypeId.TryGetValue(type.UniqueId, out var existing))
                {
                    existing.InstanceIds.Add(elementId);
                    continue;
                }

                if (excludedByTypeId.TryGetValue(type.UniqueId, out var excluded))
                {
                    excluded.AddInstance(elementId);
                    continue;
                }

                var descriptor = BuildDescriptor(document, element, type, materialNames, levels);

                // The code is a type parameter, so the rule is decided once per type from its
                // representative instance: a type that the rules exclude is marked with the stub and
                // never reaches the AI. The remaining instances only add to its count.
                var reason = ElementExclusionRules.Evaluate(
                    BuildExclusionFacts(document, element, type, descriptor));
                if (reason != ElementExclusionReason.None)
                {
                    var excludedType = new ExcludedTypeSnapshot(descriptor, reason, new List<long> { elementId });
                    excludedByTypeId.Add(type.UniqueId, excludedType);
                    excludedTypes.Add(excludedType);
                    continue;
                }

                var instanceIds = new List<long> { elementId };
                byTypeId.Add(type.UniqueId, (snapshots.Count, instanceIds));
                snapshots.Add(new ElementTypeSnapshot(descriptor, instanceIds));
            }
            catch (Exception exception)
            {
                // A single unreadable element must not abort the whole snapshot; it is counted
                // and reported in the summary instead.
                LogSkipped(element, exception, ++skipped);
            }
        }

        LogSkippedAggregate(skipped);
        return new ElementSnapshot(snapshots, skipped, missingParameter, excludedTypes);
    }

    /// <summary>
    ///     Logs only the first few skipped elements: one broken category can fail for thousands of
    ///     elements, and the rest of the count reaches the summary.
    /// </summary>
    private void LogSkipped(Element element, Exception? exception, int skippedSoFar)
    {
        if (skippedSoFar > MaxLoggedSkips) return;

        if (exception is null)
            _logger.LogWarning(
                "AssignerClass: элемент {ElementId} без типа — он пропущен.",
                element.Id.ToLong());
        else
            _logger.LogWarning(
                exception,
                "AssignerClass: не удалось прочитать элемент {ElementId} — он пропущен.",
                element.Id.ToLong());
    }

    private void LogSkippedAggregate(int skipped)
    {
        if (skipped > MaxLoggedSkips)
        {
            _logger.LogWarning(
                "AssignerClass: ещё {Count} элементов без типа или нечитаемы — они пропущены.",
                skipped - MaxLoggedSkips);
        }
    }

    /// <summary>
    ///     The ids of the categories that are collected: every model category except the default
    ///     exclusions (links, grids, levels, imported objects).
    /// </summary>
    private static List<ElementId> ResolveModelCategoryIds(Document document)
    {
        var excludedIds = new HashSet<long>(DefaultExcludedBuiltInCategories
            .Select(builtInCategory => builtInCategory.ToCategory(document))
            .Where(category => category is not null)
            .Select(category => category!.Id.ToLong()));

        return document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .Where(id => !excludedIds.Contains(id.ToLong()))
            .ToList();
    }
}
