using System;
using System.Text.RegularExpressions;

namespace BimContour.Revit.MullionMerge.Core.Definitions;

/// <summary>Case-insensitive exact-name or wildcard (<c>*</c>, <c>?</c>) matching of Revit type names.</summary>
public static class TypePatternMatcher
{
    public static bool Matches(string? typeName, string pattern)
    {
        if (string.IsNullOrWhiteSpace(typeName) || string.IsNullOrWhiteSpace(pattern)) return false;
        var mask = Regex.Escape(pattern.Trim())
            .Replace("\\*", ".*")
            .Replace("\\?", ".");
        return Regex.IsMatch(
            typeName!.Trim(),
            "\\A" + mask + "\\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
