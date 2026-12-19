using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterValidator.Core.Validation;

/// <summary>
///     Parses the user-entered list of placeholder classifier codes (e.g. «999» — «не
///     классифицировано»). Codes are separated by a comma, semicolon, pipe, space or a line break;
///     the list is trimmed, de-duplicated case-insensitively and keeps the user's order.
/// </summary>
public static class CodeListParser
{
    private static readonly char[] Separators = { ',', ';', '|', ' ', '\t', '\r', '\n' };

    /// <summary>
    ///     Parses the text into a code list. A null or blank text gives an empty list; empty tokens
    ///     are skipped; duplicates are compared case-insensitively, the first occurrence wins.
    /// </summary>
    /// <param name="text">The user-entered list; may be <see langword="null" />.</param>
    /// <returns>The trimmed codes in the user's order; empty when nothing is entered.</returns>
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
