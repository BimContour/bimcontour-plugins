using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     Compares two snapshots of the same model: one element pair per source-scoped unique id, the
///     reported differences (only-in-one-model and code changes) and the counters of both the run and
///     each category. The algorithm is the extension point for future per-code parameter checks: they
///     are added where a matched pair's code is compared.
/// </summary>
public sealed class ModelComparator
{
    /// <summary>The display order of the row kinds: missing sides first, then the code differences, then geometry.</summary>
    private static readonly ComparisonRowKind[] KindOrder =
    {
        ComparisonRowKind.OnlyInOriginal,
        ComparisonRowKind.OnlyInModified,
        ComparisonRowKind.CodeChanged,
        ComparisonRowKind.CodeAdded,
        ComparisonRowKind.CodeLost,
        ComparisonRowKind.GeometryChanged
    };

    /// <summary>
    ///     Compares the two model snapshots. Elements are matched by the source-scoped
    ///     <see cref="ElementSnapshot.UniqueId" />; every matched pair is collected, and a pair is
    ///     reported as a difference when its classification code differs or its geometry changed. The
    ///     code and the geometry are independent dimensions: a pair that changed both is reported
    ///     twice, once for the code and once for the geometry. The input order does not affect the
    ///     report: rows, matched pairs, categories and counters are deterministic.
    /// </summary>
    /// <param name="originalElements">Every compared element of the old model.</param>
    /// <param name="modifiedElements">Every compared element of the new model.</param>
    /// <param name="geometryToleranceMillimeters">
    ///     The linear tolerance of the geometry comparison, millimetres. The volume tolerance is
    ///     relative and does not depend on it.
    /// </param>
    /// <exception cref="ArgumentNullException">A snapshot list is <see langword="null" />.</exception>
    public ComparisonReport Compare(
        IReadOnlyList<ElementSnapshot> originalElements,
        IReadOnlyList<ElementSnapshot> modifiedElements,
        double geometryToleranceMillimeters = GeometryComparer.DefaultToleranceMillimeters)
    {
        if (originalElements is null) throw new ArgumentNullException(nameof(originalElements));
        if (modifiedElements is null) throw new ArgumentNullException(nameof(modifiedElements));

        var originalIndex = BuildIndex(originalElements, out var originalSideOnly);
        var modifiedIndex = BuildIndex(modifiedElements, out var modifiedSideOnly);

        var categories = new CategoryCounters();
        CountElements(originalElements, categories, isOriginal: true);
        CountElements(modifiedElements, categories, isOriginal: false);

        var rows = new List<ComparisonRow>();
        var matchedPairs = new List<MatchedElementPair>(Math.Min(originalIndex.Count, modifiedIndex.Count));
        var codeEqualCount = 0;
        var geometryEqualCount = 0;
        var geometryUnavailableCount = 0;

        foreach (var original in originalIndex.Values)
        {
            if (!modifiedIndex.TryGetValue(MatchKeyOf(original), out var modified))
            {
                rows.Add(new ComparisonRow(ComparisonRowKind.OnlyInOriginal, original, null));
                categories.For(original.CategoryName).OnlyInOriginalCount++;
                continue;
            }

            matchedPairs.Add(new MatchedElementPair(original, modified));
            var category = categories.For(modified.CategoryName);
            category.MatchedCount++;

            switch (CompareCodes(original.ClassificationCode, modified.ClassificationCode))
            {
                case CodeDifference.Equal:
                    codeEqualCount++;
                    break;
                case CodeDifference.Changed:
                    rows.Add(new ComparisonRow(ComparisonRowKind.CodeChanged, original, modified));
                    category.CodeChangedCount++;
                    break;
                case CodeDifference.Added:
                    rows.Add(new ComparisonRow(ComparisonRowKind.CodeAdded, original, modified));
                    category.CodeAddedCount++;
                    break;
                case CodeDifference.Lost:
                    rows.Add(new ComparisonRow(ComparisonRowKind.CodeLost, original, modified));
                    category.CodeLostCount++;
                    break;
            }

            // Geometry is a dimension of its own: the pair is compared regardless of its codes, and a
            // changed geometry gets a row of its own even when the code produced one as well.
            var geometryState = GeometryComparer.Compare(original.Geometry, modified.Geometry, geometryToleranceMillimeters);
            switch (geometryState)
            {
                case GeometryState.Changed:
                    rows.Add(new ComparisonRow(ComparisonRowKind.GeometryChanged, original, modified, geometryState));
                    category.GeometryChangedCount++;
                    break;
                case GeometryState.Equal:
                    geometryEqualCount++;
                    break;
                default:
                    geometryUnavailableCount++;
                    break;
            }
        }

        // The remaining elements exist on one side only: the new-only unique ids and the repeats of a
        // unique id that is already indexed (Revit ids are unique, the guard keeps the run robust).
        foreach (var modified in modifiedIndex.Values)
        {
            if (originalIndex.ContainsKey(MatchKeyOf(modified))) continue;

            rows.Add(new ComparisonRow(ComparisonRowKind.OnlyInModified, null, modified));
            categories.For(modified.CategoryName).OnlyInModifiedCount++;
        }

        foreach (var original in originalSideOnly)
        {
            rows.Add(new ComparisonRow(ComparisonRowKind.OnlyInOriginal, original, null));
            categories.For(original.CategoryName).OnlyInOriginalCount++;
        }

        foreach (var modified in modifiedSideOnly)
        {
            rows.Add(new ComparisonRow(ComparisonRowKind.OnlyInModified, null, modified));
            categories.For(modified.CategoryName).OnlyInModifiedCount++;
        }

        rows.Sort(CompareRows);
        matchedPairs.Sort(CompareMatchedPairs);

        var summary = BuildSummary(
            originalElements.Count,
            modifiedElements.Count,
            matchedPairs.Count,
            rows,
            codeEqualCount,
            geometryEqualCount,
            geometryUnavailableCount);

        return new ComparisonReport(rows, summary, BuildCategories(categories), matchedPairs);
    }

    private static ComparisonSummary BuildSummary(
        int originalElementCount,
        int modifiedElementCount,
        int matchedPairCount,
        IReadOnlyList<ComparisonRow> rows,
        int codeEqualCount,
        int geometryEqualCount,
        int geometryUnavailableCount)
    {
        var onlyInOriginal = 0;
        var onlyInModified = 0;
        var codeChanged = 0;
        var codeAdded = 0;
        var codeLost = 0;
        var geometryChanged = 0;

        foreach (var row in rows)
        {
            switch (row.Kind)
            {
                case ComparisonRowKind.OnlyInOriginal:
                    onlyInOriginal++;
                    break;
                case ComparisonRowKind.OnlyInModified:
                    onlyInModified++;
                    break;
                case ComparisonRowKind.CodeChanged:
                    codeChanged++;
                    break;
                case ComparisonRowKind.CodeAdded:
                    codeAdded++;
                    break;
                case ComparisonRowKind.CodeLost:
                    codeLost++;
                    break;
                case ComparisonRowKind.GeometryChanged:
                    geometryChanged++;
                    break;
            }
        }

        return new ComparisonSummary(
            originalElementCount,
            modifiedElementCount,
            matchedPairCount,
            onlyInOriginal,
            onlyInModified,
            codeChanged,
            codeAdded,
            codeLost,
            codeEqualCount,
            geometryChanged,
            geometryEqualCount,
            geometryUnavailableCount);
    }

    private static List<CategoryComparison> BuildCategories(CategoryCounters counters)
    {
        var categories = new List<CategoryComparison>(counters.Count);
        foreach (var entry in counters.Entries)
        {
            var value = entry.Value;
            categories.Add(new CategoryComparison(
                entry.Key,
                value.OriginalCount,
                value.ModifiedCount,
                value.MatchedCount,
                value.OnlyInOriginalCount,
                value.OnlyInModifiedCount,
                value.CodeChangedCount,
                value.CodeAddedCount,
                value.CodeLostCount,
                value.GeometryChangedCount));
        }

        categories.Sort((left, right) => string.CompareOrdinal(left.CategoryName, right.CategoryName));
        return categories;
    }

    /// <summary>
    ///     Indexes one snapshot by its match key. An empty unique id and a repeated key cannot be
    ///     matched uniquely, so such elements are kept on the side an "only in this model" row is
    ///     built for.
    /// </summary>
    private static Dictionary<string, ElementSnapshot> BuildIndex(
        IReadOnlyList<ElementSnapshot> elements,
        out List<ElementSnapshot> sideOnly)
    {
        var index = new Dictionary<string, ElementSnapshot>(elements.Count, StringComparer.Ordinal);
        sideOnly = new List<ElementSnapshot>();

        foreach (var element in elements)
        {
            if (element is null) throw new ArgumentException("The element list must not contain null.", nameof(elements));

            var key = MatchKeyOf(element);
            if (element.UniqueId.Length == 0 || index.ContainsKey(key))
            {
                sideOnly.Add(element);
                continue;
            }

            index.Add(key, element);
        }

        return index;
    }

    /// <summary>
    ///     The comparison key of one element: the unique id scoped to its source. An element of the
    ///     compared model has no source, so its key is the unique id itself; an element of a link is
    ///     keyed by the link identity too, so it never pairs with an element of the model or of
    ///     another link.
    /// </summary>
    private static string MatchKeyOf(ElementSnapshot element) =>
        element.SourceKey.Length == 0 ? element.UniqueId : element.SourceKey + "\0" + element.UniqueId;

    private static void CountElements(
        IReadOnlyList<ElementSnapshot> elements,
        CategoryCounters counters,
        bool isOriginal)
    {
        foreach (var element in elements)
        {
            var category = counters.For(element.CategoryName);
            if (isOriginal) category.OriginalCount++;
            else category.ModifiedCount++;
        }
    }

    /// <summary>Compares the codes the way the comparison defines equality: trimmed, ignoring case.</summary>
    private static CodeDifference CompareCodes(string originalCode, string modifiedCode)
    {
        if (string.Equals(originalCode, modifiedCode, StringComparison.OrdinalIgnoreCase)) return CodeDifference.Equal;

        if (originalCode.Length == 0) return CodeDifference.Added;
        if (modifiedCode.Length == 0) return CodeDifference.Lost;

        return CodeDifference.Changed;
    }

    /// <summary>
    ///     The display order of the matched pairs: source identity, then category, family, type and name
    ///     of the new model's element, then the unique id (ordinal). The source scoping makes the
    ///     unique ids unique inside a source, so the order is total.
    /// </summary>
    private static int CompareMatchedPairs(MatchedElementPair left, MatchedElementPair right)
    {
        var result = string.CompareOrdinal(left.SourceKey, right.SourceKey);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.Modified.CategoryName, right.Modified.CategoryName);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.Modified.FamilyName, right.Modified.FamilyName);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.Modified.TypeName, right.Modified.TypeName);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.Modified.Name, right.Modified.Name);
        if (result != 0) return result;

        return string.CompareOrdinal(left.UniqueId, right.UniqueId);
    }

    private static int CompareRows(ComparisonRow left, ComparisonRow right)
    {
        var result = KindOrderOf(left.Kind).CompareTo(KindOrderOf(right.Kind));
        if (result != 0) return result;

        result = string.CompareOrdinal(left.SourceKey, right.SourceKey);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.CategoryName, right.CategoryName);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.FamilyName, right.FamilyName);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.TypeName, right.TypeName);
        if (result != 0) return result;

        result = string.CompareOrdinal(left.UniqueId, right.UniqueId);
        if (result != 0) return result;

        result = CompareNullableIds(left.OriginalElementId, right.OriginalElementId);
        if (result != 0) return result;

        return CompareNullableIds(left.ModifiedElementId, right.ModifiedElementId);
    }

    private static int KindOrderOf(ComparisonRowKind kind)
    {
        for (var index = 0; index < KindOrder.Length; index++)
        {
            if (KindOrder[index] == kind) return index;
        }

        return KindOrder.Length;
    }

    private static int CompareNullableIds(long? left, long? right)
    {
        if (left is null && right is null) return 0;
        if (left is null) return -1;
        if (right is null) return 1;

        return left.Value.CompareTo(right.Value);
    }

    /// <summary>How the code of a matched pair differs.</summary>
    private enum CodeDifference
    {
        Equal,
        Changed,
        Added,
        Lost
    }

    /// <summary>The per-category counters while the report is built.</summary>
    private sealed class CategoryCounters
    {
        private readonly Dictionary<string, CategoryCounter> _counters = new(StringComparer.Ordinal);

        public int Count => _counters.Count;

        public IEnumerable<KeyValuePair<string, CategoryCounter>> Entries => _counters;

        public CategoryCounter For(string categoryName)
        {
            if (_counters.TryGetValue(categoryName, out var counter)) return counter;

            counter = new CategoryCounter();
            _counters.Add(categoryName, counter);
            return counter;
        }
    }

    /// <summary>The mutable counters of one category.</summary>
    private sealed class CategoryCounter
    {
        public int OriginalCount;
        public int ModifiedCount;
        public int MatchedCount;
        public int OnlyInOriginalCount;
        public int OnlyInModifiedCount;
        public int CodeChangedCount;
        public int CodeAddedCount;
        public int CodeLostCount;
        public int GeometryChangedCount;
    }
}
