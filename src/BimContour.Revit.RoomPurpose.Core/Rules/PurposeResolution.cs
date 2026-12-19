namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     The resolved value for one door: the matched rule's result, or the default when no rule
///     matched. A room rule also reports whether a room of a linked model took part in the decision, so
///     the results can be marked with «(связь)».
/// </summary>
public sealed class PurposeResolution
{
    public PurposeResolution(string value, RuleSource? matchedSource, bool usedLinkedRooms = false)
    {
        Value = value ?? string.Empty;
        MatchedSource = matchedSource;
        UsedLinkedRooms = usedLinkedRooms;
    }

    /// <summary>The value to write into the door's target parameter.</summary>
    public string Value { get; }

    /// <summary>The source of the matched rule; <see langword="null" /> when the default value applies.</summary>
    public RuleSource? MatchedSource { get; }

    /// <summary>
    ///     Whether the matched room rule was decided by a room of a linked model. Always
    ///     <see langword="false" /> for the default value and for the sources that do not read rooms.
    /// </summary>
    public bool UsedLinkedRooms { get; }
}
