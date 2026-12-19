using System;
using System.Collections.Generic;
using System.Text;

namespace BimContour.Revit.LinkedElementFinder.Core.Naming;

/// <summary>
///     Builds the name of the «Поиск в связях» 3D view. Revit rejects a few characters in view
///     names, silently renames duplicates and truncates long names, so the name is sanitized here and
///     uniquified against the names already present in the document.
/// </summary>
public static class ViewNameBuilder
{
    /// <summary>The longest view name the plugin builds; Revit's own limit is higher, this stays readable.</summary>
    public const int MaxLength = 100;

    /// <summary>The characters Revit forbids in a view name (the same set as for file names).</summary>
    private static readonly char[] Forbidden = { '\\', '/', ':', '*', '?', '"', '<', '>', '|', '\t', '\r', '\n' };

    /// <summary>
    ///     Replaces forbidden characters with a dash, collapses whitespace and truncates the result.
    ///     Returns an empty string for empty input.
    /// </summary>
    public static string Sanitize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;

        var source = name!;
        var builder = new StringBuilder(source.Length);
        var previousWasSpace = false;

        foreach (var character in source.Trim())
        {
            var current = Array.IndexOf(Forbidden, character) >= 0 ? '-' : character;
            var isSpace = char.IsWhiteSpace(current);

            if (isSpace)
            {
                if (previousWasSpace) continue;
                builder.Append(' ');
            }
            else
            {
                builder.Append(current);
            }

            previousWasSpace = isSpace;
        }

        var sanitized = builder.ToString().Trim();
        return sanitized.Length <= MaxLength ? sanitized : sanitized.Substring(0, MaxLength).TrimEnd();
    }

    /// <summary>
    ///     Builds a per-element view name: <c>«поиск» — «связь» — ID 123456</c>. The id is omitted when
    ///     it is not positive, and the source name is omitted for a batch view.
    /// </summary>
    public static string Build(string? prefix, string? sourceName, long elementId)
    {
        var parts = new List<string>(3);

        var cleanPrefix = Sanitize(prefix);
        if (cleanPrefix.Length > 0) parts.Add(cleanPrefix);

        var cleanSource = Sanitize(sourceName);
        if (cleanSource.Length > 0) parts.Add(cleanSource);

        if (elementId > 0) parts.Add("ID " + elementId);

        return Sanitize(string.Join(" — ", parts));
    }

    /// <summary>
    ///     Returns a name that is not in <paramref name="existingNames" />: the candidate itself, or
    ///     <c>candidate (2)</c>, <c>candidate (3)</c>, … Comparison is case-insensitive, like Revit's.
    /// </summary>
    public static string EnsureUnique(string candidate, IEnumerable<string> existingNames)
    {
        if (existingNames is null) return candidate;

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in existingNames)
        {
            if (!string.IsNullOrEmpty(name)) taken.Add(name);
        }

        if (!taken.Contains(candidate)) return candidate;

        var original = Sanitize(candidate);
        for (var suffix = 2; suffix < 1000; suffix++)
        {
            var suffixText = " (" + suffix + ")";
            var head = original.Length + suffixText.Length > MaxLength
                ? original.Substring(0, Math.Max(1, MaxLength - suffixText.Length)).TrimEnd()
                : original;

            var next = head + suffixText;
            if (!taken.Contains(next)) return next;
        }

        return original + " (" + Guid.NewGuid().ToString("N").Substring(0, 6) + ")";
    }
}
