using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     Resolves the value for one element. The first matching base rule (a rule without a base-result
///     filter) decides the value, and the first matching refinement whose base-result filter accepts
///     that value replaces it — so a special case can override the regular result without touching any
///     other element. A match reads the element's own hatch flag for hatch rules, its family/type names
///     for element name rules, the host wall type's parameter for wall rules, the adjacent rooms'
///     parameters and names for room rules (all, any or a pair of different values according to the
///     rule's source and match mode). When nothing matches, the configured default applies. A room rule
///     also reports whether a room of a linked model took part in the decision, so the results table can
///     mark the value with «(связь)».
/// </summary>
public static class PurposeResolver
{
    /// <summary>
    ///     Resolves the fill value for the given element context. Unusable rules (a half-edited row)
    ///     are skipped, so they can never shadow a usable rule below them.
    /// </summary>
    public static PurposeResolution Resolve(PurposeRuleSet settings, PurposeContext context)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (context is null) throw new ArgumentNullException(nameof(context));

        var baseResolution = ResolveBase(settings, context);

        foreach (var rule in settings.Rules)
        {
            if (!IsRefinement(rule) || !rule!.IsUsable) continue;
            if (!FilterContains(rule.BaseResultFilter, baseResolution.Value)) continue;

            var (matched, usedLinkedRooms) = Match(rule, context);
            if (matched) return new PurposeResolution(rule.ResultValue, rule.Source, usedLinkedRooms);
        }

        return baseResolution;
    }

    /// <summary>
    ///     Resolves one rule only, for the «Назначение» tab: a refinement applies only when the base
    ///     result is one the rule refines. Returns <see langword="null" /> when the rule does not match,
    ///     so the element stays untouched.
    /// </summary>
    public static PurposeResolution? ResolveSingle(PurposeRuleSet settings, PurposeRule rule, PurposeContext context)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (rule is null) throw new ArgumentNullException(nameof(rule));
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (!rule.IsUsable) return null;

        if (IsRefinement(rule))
        {
            var baseResolution = ResolveBase(settings, context);
            if (!FilterContains(rule.BaseResultFilter, baseResolution.Value)) return null;
        }

        var (matched, usedLinkedRooms) = Match(rule, context);
        return matched ? new PurposeResolution(rule.ResultValue, rule.Source, usedLinkedRooms) : null;
    }

    /// <summary>The first matching base rule, or the default when none matches.</summary>
    private static PurposeResolution ResolveBase(PurposeRuleSet settings, PurposeContext context)
    {
        foreach (var rule in settings.Rules)
        {
            if (rule is null || !rule.IsUsable || IsRefinement(rule)) continue;

            var (matched, usedLinkedRooms) = Match(rule, context);
            if (matched) return new PurposeResolution(rule.ResultValue, rule.Source, usedLinkedRooms);
        }

        return new PurposeResolution(settings.DefaultResult, null);
    }

    private static bool IsRefinement(PurposeRule? rule) =>
        rule is not null && !string.IsNullOrWhiteSpace(rule.BaseResultFilter);

    /// <summary>Whether the base result is one of the filter's values; the comparison is ordinal.</summary>
    private static bool FilterContains(string baseResultFilter, string baseResult) =>
        baseResultFilter
            .Split(NameMarkerMatcher.Separator)
            .Any(value =>
            {
                var trimmed = value.Trim();
                return trimmed.Length > 0
                       && string.Equals(trimmed, baseResult.Trim(), StringComparison.Ordinal);
            });

    /// <summary>
    ///     Whether the rule matches and — for a room rule — whether a room of a linked model took part
    ///     in the decision, so the result can be marked with «(связь)».
    /// </summary>
    private static (bool Matched, bool UsedLinkedRooms) Match(PurposeRule rule, PurposeContext context)
    {
        if (!rule.IsUsable) return (false, false);

        return rule.Source switch
        {
            RuleSource.Hatch => (context.IsHatch, false),
            RuleSource.ElementName => (MatchesElementName(context, rule), false),
            RuleSource.WallHost => (MatchesWall(context, rule), false),
            RuleSource.Rooms => MatchesRooms(context.Rooms, rule, requiresNameMarker: false),
            RuleSource.RoomsPair => MatchesRoomPair(context.Rooms, rule),
            RuleSource.RoomsNamed => MatchesRooms(context.Rooms, rule, requiresNameMarker: true),
            _ => (false, false)
        };
    }

    private static bool MatchesWall(PurposeContext context, PurposeRule rule) =>
        context.WallParameterValues.TryGetValue(rule.ParameterName, out var value)
        && Matches(value, rule.ExpectedValue);

    /// <summary>
    ///     An element name rule matches when the family or the type name contains the rule's markers.
    /// </summary>
    private static bool MatchesElementName(PurposeContext context, PurposeRule rule) =>
        NameMarkerMatcher.Matches(context.FamilyName, rule.NameMarker)
        || NameMarkerMatcher.Matches(context.TypeName, rule.NameMarker);

    /// <summary>
    ///     Matches one room against the rule's parameter value; a rule without an expected value (the
    ///     room name source checking the name alone) matches every room.
    /// </summary>
    private static bool MatchesRoom(PurposeRoom room, PurposeRule rule) =>
        string.IsNullOrWhiteSpace(rule.ExpectedValue)
        || (room.ParameterValues.TryGetValue(rule.ParameterName, out var value)
            && Matches(value, rule.ExpectedValue));

    /// <summary>
    ///     Matches the adjacent rooms against the rule's parameter (and the room name marker for the
    ///     room name source). In <see cref="RoomsMatchMode.All" /> the door needs both rooms and every
    ///     one of them must match; in <see cref="RoomsMatchMode.Any" /> one matching room is enough.
    /// </summary>
    private static (bool Matched, bool UsedLinkedRooms) MatchesRooms(
        IReadOnlyList<PurposeRoom> rooms,
        PurposeRule rule,
        bool requiresNameMarker)
    {
        var matchingRooms = new List<PurposeRoom>();
        foreach (var room in rooms)
        {
            if (!MatchesRoom(room, rule)) continue;
            if (requiresNameMarker && !NameMarkerMatcher.Matches(room.Name, rule.NameMarker)) continue;
            matchingRooms.Add(room);
        }

        var matched = rule.MatchMode == RoomsMatchMode.All
            ? rooms.Count >= 2 && matchingRooms.Count == rooms.Count
            : matchingRooms.Count > 0;

        return (matched, matched && ContainsLinkedRoom(matchingRooms));
    }

    /// <summary>
    ///     Matches the adjacent rooms as a pair: one room's value contains the rule's expected value and
    ///     the other room's value contains the rule's marker. The direction (FromRoom/ToRoom) does not
    ///     matter; a door with fewer than two readable rooms never matches.
    /// </summary>
    private static (bool Matched, bool UsedLinkedRooms) MatchesRoomPair(IReadOnlyList<PurposeRoom> rooms, PurposeRule rule)
    {
        for (var first = 0; first < rooms.Count; first++)
        {
            if (!ContainsRoomValue(rooms[first], rule, rule.ExpectedValue)) continue;

            for (var second = 0; second < rooms.Count; second++)
            {
                if (second == first) continue;
                if (!ContainsRoomValue(rooms[second], rule, rule.NameMarker)) continue;

                return (true, rooms[first].Source is not null || rooms[second].Source is not null);
            }
        }

        return (false, false);
    }

    /// <summary>Whether at least one of the rooms belongs to a linked model.</summary>
    private static bool ContainsLinkedRoom(IReadOnlyList<PurposeRoom> rooms) =>
        rooms.Any(room => room.Source is not null);

    /// <summary>Whether the room's rule parameter contains the text; comparison is case-insensitive.</summary>
    private static bool ContainsRoomValue(PurposeRoom room, PurposeRule rule, string text) =>
        room.ParameterValues.TryGetValue(rule.ParameterName, out var value)
        && NameMarkerMatcher.Matches(value, text);

    /// <summary>
    ///     An ordinal comparison of the trimmed values; an empty parameter value never matches.
    /// </summary>
    private static bool Matches(string? value, string expected) =>
        !string.IsNullOrWhiteSpace(value)
        && string.Equals(value!.Trim(), expected.Trim(), StringComparison.Ordinal);
}
