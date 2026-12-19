using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ElementVolume.Core.Materials;

/// <summary>
///     The exclusion rules of the volume calculation: a material is left out of the element volume
///     when its name contains any of the configured substrings. The comparison is case-insensitive
///     and culture-independent (<see cref="StringComparison.OrdinalIgnoreCase" />), because material
///     names in a Revit model are user text, not natural-language content.
/// </summary>
public sealed class MaterialNameFilter
{
    /// <summary>The separators of the exclusion string: a semicolon and a comma.</summary>
    private static readonly char[] Separators = [';', ','];

    /// <summary>
    ///     Creates the filter from the already split substrings. Empty and whitespace-only entries are
    ///     dropped; duplicates are matched case-insensitively and kept once.
    /// </summary>
    /// <param name="patterns">The substrings that exclude a material.</param>
    public MaterialNameFilter(IEnumerable<string> patterns)
    {
        if (patterns is null) throw new ArgumentNullException(nameof(patterns));

        var parsed = new List<string>();
        foreach (var pattern in patterns)
        {
            var trimmed = pattern?.Trim();
            if (trimmed is null || trimmed.Length == 0) continue;
            if (parsed.Contains(trimmed, StringComparer.OrdinalIgnoreCase)) continue;

            parsed.Add(trimmed);
        }

        Patterns = parsed;
    }

    /// <summary>The distinct substrings that exclude a material, in the configured order.</summary>
    public IReadOnlyList<string> Patterns { get; }

    /// <summary>Whether no exclusion is configured, so every material counts.</summary>
    public bool IsEmpty => Patterns.Count == 0;

    /// <summary>
    ///     Parses the user input of the «Исключаемые материалы» field: substrings separated by
    ///     semicolons and/or commas. <see langword="null" /> and whitespace parse to an empty filter.
    /// </summary>
    /// <param name="text">The raw field text.</param>
    public static MaterialNameFilter Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new MaterialNameFilter(Array.Empty<string>());

        return new MaterialNameFilter(text!.Split(Separators, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    ///     Whether the material is excluded from the volume: its name contains at least one configured
    ///     substring. A missing name is never excluded — the volume of an unreadable material is safer
    ///     to count than to drop.
    /// </summary>
    /// <param name="materialName">The material name as Revit reports it.</param>
    public bool IsExcluded(string? materialName)
    {
        if (string.IsNullOrWhiteSpace(materialName) || Patterns.Count == 0) return false;

        foreach (var pattern in Patterns)
        {
            if (materialName!.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }

        return false;
    }
}
