using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Reads the document's categories for the category pickers. The plugin persists
///     <c>BuiltInCategory</c> names, so every pair is the enum name plus the localized label the user
///     sees; the Revit API stays in this layer.
/// </summary>
internal static class CategoryCatalog
{
    /// <summary>
    ///     The model categories — the ones the AI classifies — with their localized names, sorted by
    ///     name. A category without a defined <c>BuiltInCategory</c> name cannot be persisted in a
    ///     position or in the exclusion list and is skipped.
    /// </summary>
    public static List<(string BicName, string DisplayName)> ReadModelCategories(Document? document)
    {
        var categories = new List<(string BicName, string DisplayName)>();
        if (document is null) return categories;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            if (category.CategoryType != CategoryType.Model) continue;
            if (!TryReadCategory(category, seen, out var pair)) continue;

            categories.Add(pair);
        }

        categories.Sort((left, right) =>
            string.Compare(left.DisplayName, right.DisplayName, StringComparison.OrdinalIgnoreCase));

        return categories;
    }

    /// <summary>
    ///     The localized labels of every named category of the document, keyed by the
    ///     <c>BuiltInCategory</c> name. The exclusion picker resolves the auxiliary categories
    ///     (sheets, detail items) that are not model categories through it.
    /// </summary>
    public static Dictionary<string, string> ReadLabels(Document? document)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        if (document is null) return labels;

        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            if (string.IsNullOrWhiteSpace(category.Name)) continue;

            var bicName = BuiltInCategoryName(category.Id);
            if (bicName.Length == 0 || labels.ContainsKey(bicName)) continue;

            labels[bicName] = category.Name;
        }

        return labels;
    }

    private static bool TryReadCategory(
        Category category,
        HashSet<string> seen,
        out (string BicName, string DisplayName) pair)
    {
        pair = default;
        if (string.IsNullOrWhiteSpace(category.Name)) return false;

        var bicName = BuiltInCategoryName(category.Id);
        if (bicName.Length == 0 || !seen.Add(bicName)) return false;

        pair = (bicName, category.Name);
        return true;
    }

    private static string BuiltInCategoryName(ElementId categoryId)
    {
        // BuiltInCategory is backed by Int64 from Revit 2024 on; Enum.IsDefined throws when the
        // value's type does not match the enum's underlying type. The older builds are Int32.
#if REVIT2024_OR_GREATER
        var value = categoryId.ToLong();
        return Enum.IsDefined(typeof(BuiltInCategory), value)
            ? ((BuiltInCategory)(object)value).ToString()
            : string.Empty;
#else
        var value = (int)categoryId.ToLong();
        return Enum.IsDefined(typeof(BuiltInCategory), value)
            ? ((BuiltInCategory)value).ToString()
            : string.Empty;
#endif
    }
}
