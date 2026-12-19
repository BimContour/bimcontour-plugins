using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     Helpers of the categories excluded from the AI: the settings carry <c>BuiltInCategory</c>
///     names, while the Revit API works with the per-document category ids. A name that does not
///     resolve to a category of the current document is a no-op: the list is user-editable and may
///     outlive a document.
/// </summary>
internal static class ExcludedCategoryNames
{
    /// <summary>
    ///     Trims and deduplicates the configured names, dropping empty entries. An empty list means
    ///     the user excluded nothing.
    /// </summary>
    public static List<string> Normalize(IReadOnlyList<string>? names)
    {
        var normalized = new List<string>();
        if (names is null) return normalized;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;

            var trimmed = name.Trim();
            if (seen.Add(trimmed)) normalized.Add(trimmed);
        }

        return normalized;
    }

    /// <summary>
    ///     The localized label of a named category, resolved without a document (the session language
    ///     is fixed). Used for the status line when the document categories are not read yet.
    /// </summary>
    public static string? LabelOf(string bicName)
    {
        if (!Enum.TryParse(bicName, out BuiltInCategory builtInCategory)) return null;

        try
        {
            return LabelUtils.GetLabelFor(builtInCategory);
        }
        catch (Exception)
        {
            // Some enum members have no label in the current session and throw.
            return null;
        }
    }

    /// <summary>
    ///     Resolves the names into the category ids of the document, in the configured order and
    ///     without duplicates. Unresolvable names are skipped.
    /// </summary>
    public static List<ElementId> ResolveCategoryIds(Document document, IReadOnlyList<string>? names)
    {
        var ids = new List<ElementId>();
        var seen = new HashSet<long>();
        foreach (var name in Normalize(names))
        {
            if (!Enum.TryParse(name, out BuiltInCategory builtInCategory)) continue;

            try
            {
                var category = builtInCategory.ToCategory(document);
                if (category is null || !seen.Add(category.Id.ToLong())) continue;

                ids.Add(category.Id);
            }
            catch (Exception)
            {
                // A handful of enum members are invalid in project documents and throw when
                // resolved; excluding them is a no-op.
            }
        }

        return ids;
    }
}
