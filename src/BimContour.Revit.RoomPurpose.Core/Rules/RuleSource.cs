namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     Where a rule reads its condition from.
/// </summary>
public enum RuleSource
{
    /// <summary>
    ///     The element itself: the rule matches when the element is a hatch — its family or type name
    ///     contains «люк» or «лючок» (see <see cref="HatchDetector" />).
    /// </summary>
    Hatch,

    /// <summary>
    ///     The element's own family or type name: the rule matches when the name contains any of the
    ///     rule's markers (see <see cref="NameMarkerMatcher" />).
    /// </summary>
    ElementName,

    /// <summary>The parameter of the door's host wall type.</summary>
    WallHost,

    /// <summary>The parameter of the rooms on either side of the door (FromRoom/ToRoom).</summary>
    Rooms,

    /// <summary>
    ///     The parameter of both adjacent rooms read as a pair with two different texts: one room's
    ///     value must contain the rule's expected value and the other room's value the rule's marker
    ///     (see <see cref="NameMarkerMatcher" />; the direction does not matter). The door needs both
    ///     rooms, so a side without a room never matches; <see cref="PurposeRule.MatchMode" /> is not
    ///     used.
    /// </summary>
    RoomsPair,

    /// <summary>
    ///     The parameter of the adjacent rooms read together with the rule's name marker: a room matches
    ///     when its name contains the marker (see <see cref="NameMarkerMatcher" />) and — when the rule
    ///     has an expected value — its parameter value equals that value; without an expected value the
    ///     rule matches by the room name alone. In <see cref="RoomsMatchMode.All" /> every adjacent room
    ///     must match, in <see cref="RoomsMatchMode.Any" /> one matching room is enough. The built-in
    ///     sanitary cabin, ПУИ and ventilation chamber conditions use it.
    /// </summary>
    RoomsNamed
}
