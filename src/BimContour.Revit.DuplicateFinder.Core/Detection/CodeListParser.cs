using System;
using System.Collections.Generic;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     Parses the user-entered list of classification codes that must not be treated as duplicates.
///     Codes are separated by a comma, semicolon, pipe, space or a line break; the list is trimmed,
///     de-duplicated case-insensitively and keeps the user's order.
/// </summary>
public static class CodeListParser
{
    private static readonly char[] Separators = { ',', ';', '|', ' ', '\t', '\r', '\n' };

    /// <summary>
    ///     Parses the text into a code list. A null or blank text gives an empty list; empty tokens are
    ///     skipped; duplicates are compared case-insensitively, the first occurrence wins.
    /// </summary>
    public static IReadOnlyList<string> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();

        var codes = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in text!.Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var code = token.Trim();
            if (code.Length == 0) continue;
            if (!seen.Add(code)) continue;

            codes.Add(code);
        }

        return codes;
    }
}
