using System;
using System.Linq;

namespace BimContour.Revit.ModelInitializator.Core.Naming;

/// <summary>
///     Makes a name acceptable to Revit, which rejects a fixed set of characters in element names.
/// </summary>
public static class RevitName
{
    private static readonly char[] Prohibited =
    {
        '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~'
    };

    /// <summary>
    ///     Replaces the characters Revit prohibits in names with spaces, collapses repeated whitespace
    ///     and trims the result. Returns <c>«Вид»</c> when nothing meaningful remains.
    /// </summary>
    public static string Sanitize(string name) => Sanitize(name, "Вид");

    /// <summary>
    ///     Replaces the characters Revit prohibits in names with spaces, collapses repeated whitespace
    ///     and trims the result. Returns <paramref name="fallback" /> when nothing meaningful remains.
    /// </summary>
    public static string Sanitize(string name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;

        var replaced = new string(name.Select(character => Prohibited.Contains(character) ? ' ' : character).ToArray());
        var collapsed = string.Join(" ", replaced.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return collapsed.Length == 0 ? fallback : collapsed;
    }
}
