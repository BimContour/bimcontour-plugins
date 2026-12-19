using System;
using System.Text.RegularExpressions;

namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     Identifies a hatch (an access panel) by the element's family or type name: the name contains
///     the word «люк» or «лючок» in any case and case form. Whole-word matching keeps unrelated
///     names that merely start with the same letters («Люкарна», «люкс») from being treated as
///     hatches.
/// </summary>
public static class HatchDetector
{
    private static readonly string[] HatchWords =
    [
        "люк", "люка", "люке", "люки", "люков", "люком", "люку", "люкам", "люками", "люках",
        "лючок", "лючка", "лючке", "лючки", "лючков", "лючком", "лючку", "лючкам", "лючками", "лючках"
    ];

    /// <summary>
    ///     The marker must be a whole word: a preceding or following letter («Люкарна», «люкс»)
    ///     makes the name a non-hatch.
    /// </summary>
    private static readonly Regex HatchWordPattern = new(
        @"(?<![\p{L}])(" + string.Join("|", HatchWords) + @")(?![\p{L}])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    ///     Whether the family or type name marks the element a hatch. A missing or empty name never
    ///     marks one.
    /// </summary>
    public static bool IsHatchName(string? familyName, string? typeName) =>
        ContainsHatchWord(familyName) || ContainsHatchWord(typeName);

    private static bool ContainsHatchWord(string? name) =>
        !string.IsNullOrWhiteSpace(name) && HatchWordPattern.IsMatch(name!);
}
