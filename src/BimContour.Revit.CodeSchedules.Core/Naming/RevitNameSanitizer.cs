using System;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.Naming;

/// <summary>
///     Makes a schedule name acceptable to Revit, which rejects a fixed set of characters in
///     element names.
/// </summary>
public static class RevitNameSanitizer
{
    private static readonly char[] Prohibited =
    {
        '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~'
    };

    /// <summary>
    ///     Replaces the characters Revit prohibits in names with spaces, collapses repeated
    ///     whitespace and trims the result. Returns <c>«Спецификация»</c> when nothing meaningful
    ///     remains.
    /// </summary>
    public static string Sanitize(string name) => Sanitize(name, "Спецификация");

    /// <summary>
    ///     Replaces the characters Revit prohibits in names with spaces, collapses repeated
    ///     whitespace and trims the result. Returns <paramref name="fallback" /> when nothing
    ///     meaningful remains.
    /// </summary>
    public static string Sanitize(string name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;

        var replaced = new string(name.Select(character => Prohibited.Contains(character) ? ' ' : character).ToArray());
        var collapsed = string.Join(" ", replaced.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return collapsed.Length == 0 ? fallback : collapsed;
    }
}
