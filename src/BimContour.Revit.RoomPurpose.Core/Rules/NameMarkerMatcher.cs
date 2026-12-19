using System;

namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     Matches a text against the markers of a rule: the text contains any of the marker texts, in
///     any case. A rule stores its markers in one field separated by <see cref="Separator" />; the
///     matcher serves the room names of the room rules, the family/type names of the element name
///     rule and the other room's parameter value of the room pair rule.
/// </summary>
public static class NameMarkerMatcher
{
    /// <summary>The separator between alternative marker texts in a rule field.</summary>
    public const char Separator = ';';

    /// <summary>
    ///     Whether the text contains any marker. A missing text and an empty marker list never match;
    ///     every marker is trimmed and compared without regard to case.
    /// </summary>
    public static bool Matches(string? text, string? markers)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(markers)) return false;

        foreach (var marker in markers!.Split(Separator))
        {
            var trimmed = marker.Trim();
            if (trimmed.Length > 0 && text!.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        return false;
    }
}
