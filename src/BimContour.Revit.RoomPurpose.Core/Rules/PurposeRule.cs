namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     One business rule of the fill: when the parameter <see cref="ParameterName" /> read from
///     <see cref="Source" /> equals <see cref="ExpectedValue" />, the result is
///     <see cref="ResultValue" />. A <see cref="RuleSource.Hatch" /> rule has no parameter: it
///     matches when the element itself is a hatch, and only <see cref="ResultValue" /> matters. An
///     <see cref="RuleSource.ElementName" /> rule has no parameter either: it matches when the
///     element's family or type name contains <see cref="NameMarker" />. A room rule matches when the
///     adjacent rooms satisfy the condition according to <see cref="MatchMode" />; a
///     <see cref="RuleSource.RoomsNamed" /> rule additionally requires each matching room's name to
///     contain <see cref="NameMarker" />, while a <see cref="RuleSource.RoomsPair" /> rule reads both
///     rooms as a pair: one room's value contains <see cref="ExpectedValue" />, the other room's value
///     contains <see cref="NameMarker" />.
/// </summary>
/// <remarks>
///     A rule with an empty <see cref="BaseResultFilter" /> is a base rule: the first matching base
///     rule decides the value. A rule with a filter is a refinement: it applies only when the base
///     result is one of the filter's values, so a special case (a glazed door) can replace the value
///     the regular conditions would produce without affecting any other element.
/// </remarks>
public sealed class PurposeRule
{
    public PurposeRule(
        RuleSource source,
        string parameterName,
        string expectedValue,
        string resultValue,
        string nameMarker = "",
        RoomsMatchMode? matchMode = null,
        string baseResultFilter = "")
    {
        Source = source;
        ParameterName = parameterName ?? string.Empty;
        ExpectedValue = expectedValue ?? string.Empty;
        ResultValue = resultValue ?? string.Empty;
        NameMarker = nameMarker ?? string.Empty;
        MatchMode = matchMode ?? DefaultMatchModeFor(source);
        BaseResultFilter = baseResultFilter ?? string.Empty;
    }

    public RuleSource Source { get; }

    /// <summary>
    ///     The parameter the rule reads: a type parameter of the host wall for
    ///     <see cref="RuleSource.WallHost" />, a parameter of the adjacent rooms for
    ///     <see cref="RuleSource.Rooms" />, <see cref="RuleSource.RoomsPair" /> and
    ///     <see cref="RuleSource.RoomsNamed" /> (for the room name source only when the rule also
    ///     checks a value). Ignored for <see cref="RuleSource.Hatch" /> and
    ///     <see cref="RuleSource.ElementName" />.
    /// </summary>
    public string ParameterName { get; }

    /// <summary>
    ///     The parameter value that triggers the rule; for <see cref="RuleSource.RoomsPair" /> the
    ///     text one of the two rooms must contain, for <see cref="RuleSource.RoomsNamed" /> the room's
    ///     value — an empty value makes that source match by the room name alone. Ignored for
    ///     <see cref="RuleSource.Hatch" /> and <see cref="RuleSource.ElementName" />.
    /// </summary>
    public string ExpectedValue { get; }

    /// <summary>The value written into the element's target parameter when the rule matches.</summary>
    public string ResultValue { get; }

    /// <summary>
    ///     The marker texts the values must contain: the element's family and type names for
    ///     <see cref="RuleSource.ElementName" />, the room names for
    ///     <see cref="RuleSource.RoomsNamed" /> and the other room's parameter value for
    ///     <see cref="RuleSource.RoomsPair" />. Alternatives are separated by
    ///     <see cref="NameMarkerMatcher.Separator" />. Ignored for every other source. An empty marker
    ///     makes those sources unusable.
    /// </summary>
    public string NameMarker { get; }

    /// <summary>
    ///     Whether every adjacent room must satisfy the condition or one is enough. Ignored for
    ///     <see cref="RuleSource.Hatch" />, <see cref="RuleSource.ElementName" />,
    ///     <see cref="RuleSource.RoomsPair" /> and <see cref="RuleSource.WallHost" />.
    /// </summary>
    public RoomsMatchMode MatchMode { get; }

    /// <summary>
    ///     The base results a refinement applies to, separated by
    ///     <see cref="NameMarkerMatcher.Separator" />; an empty value makes the rule a base rule. A
    ///     refinement is checked after the base result is resolved.
    /// </summary>
    public string BaseResultFilter { get; }

    /// <summary>
    ///     The match mode a new rule of the given source starts with: the room name source requires
    ///     both rooms, every other source takes any room.
    /// </summary>
    public static RoomsMatchMode DefaultMatchModeFor(RuleSource source) =>
        source == RuleSource.RoomsNamed ? RoomsMatchMode.All : RoomsMatchMode.Any;

    /// <summary>
    ///     Whether the rule can ever match: it has a result value; a hatch rule needs nothing else, an
    ///     element name rule needs its markers, the room pair rule the parameter, the expected value and
    ///     its marker, the room name rule its marker (and a parameter when it also checks a value),
    ///     every other source the parameter name and the expected value. An unusable rule is skipped by
    ///     the resolver, so a half-edited row in the UI cannot break a run.
    /// </summary>
    public bool IsUsable =>
        !string.IsNullOrWhiteSpace(ResultValue)
        && Source switch
        {
            RuleSource.Hatch => true,
            RuleSource.ElementName => !string.IsNullOrWhiteSpace(NameMarker),
            RuleSource.RoomsPair => !string.IsNullOrWhiteSpace(ParameterName)
                && !string.IsNullOrWhiteSpace(ExpectedValue)
                && !string.IsNullOrWhiteSpace(NameMarker),
            RuleSource.RoomsNamed => !string.IsNullOrWhiteSpace(NameMarker)
                && (string.IsNullOrWhiteSpace(ExpectedValue) || !string.IsNullOrWhiteSpace(ParameterName)),
            _ => !string.IsNullOrWhiteSpace(ParameterName) && !string.IsNullOrWhiteSpace(ExpectedValue)
        };
}
