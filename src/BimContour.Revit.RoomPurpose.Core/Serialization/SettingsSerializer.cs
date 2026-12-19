using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.Core.Serialization;

/// <summary>
///     Serializes <see cref="PurposeRuleSet" /> to and from the JSON string stored in the
///     document's Extensible Storage.
/// </summary>
/// <remarks>
///     Uses <see cref="DataContractJsonSerializer" /> (base class library) rather than
///     <c>System.Text.Json</c> so the payload keeps working in a Debug Revit process where other
///     add-ins preload conflicting <c>System.Memory</c>/<c>Microsoft.Bcl.AsyncInterfaces</c> versions.
/// </remarks>
public sealed class SettingsSerializer
{
    /// <summary>The payload version this serializer writes; every older version is migrated on read.</summary>
    private const int CurrentVersion = 10;

    /// <summary>
    ///     The payload version that introduced the editable door filter parameter name. An older payload
    ///     that still carries a name reads with the built-in default instead: the field was removed for a
    ///     while, and the names those payloads hold include the mistyped «Код по типоразмеру» that
    ///     silently excluded every door.
    /// </summary>
    private const int DoorFilterParameterVersion = 7;

    /// <summary>The payload version that introduced the hatch rule; an older payload gets it added.</summary>
    private const int HatchRuleVersion = 2;

    /// <summary>The payload version that introduced the sanitary room rule; an older payload gets it added.</summary>
    private const int SanitaryRuleVersion = 3;

    /// <summary>The payload version that introduced the element name rule; an older payload gets it added.</summary>
    private const int ElementNameRuleVersion = 5;

    /// <summary>The payload version that made the element name rule a refinement of the base results.</summary>
    private const int ElementNameRefinementVersion = 6;

    /// <summary>
    ///     The payload version that changed the built-in owner's office and non-removable conditions: the
    ///     owner's office condition became a room pair (an owner's office next to a common area) and the
    ///     wall-based non-removable condition became a room condition (both rooms are owner's offices).
    /// </summary>
    private const int OwnerOfficeConditionsVersion = 8;

    /// <summary>
    ///     The payload version that made the room name condition a general «room name + assignment»
    ///     source and added the built-in ПУИ condition: a common area room whose name marks a cleaning
    ///     equipment room is a service room.
    /// </summary>
    private const int MopNameRuleVersion = 9;

    /// <summary>
    ///     The payload version that let the room name source match by the room name alone (an empty
    ///     expected value) and added the built-in ventilation chamber condition: a room whose name
    ///     contains «Венткамера» is a technical room.
    /// </summary>
    private const int VentNameRuleVersion = 10;

    /// <summary>The serialized name of the room name source before it stopped being sanitary-only.</summary>
    private const string LegacySanitarySourceName = "RoomsSanitary";

    /// <summary>The room assignment value of an owner's office; the sanitary rule is placed after it.</summary>
    private const string OwnerOfficeValue = PurposeRuleSet.DefaultOwnerOfficeValue;

    /// <summary>The classifier code the old built-in non-removable wall condition expected.</summary>
    private const string NonRemovableWallCode = "09.02.04";

    /// <summary>The room assignment value of a service room.</summary>
    private const string ServiceRoomsValue = "Служебные помещения";

    /// <summary>The room assignment value of a technical room; the ПУИ condition is placed after it.</summary>
    private const string TechnicalRoomsValue = "Технические помещения";

    /// <summary>Serializes the settings to JSON.</summary>
    public string Serialize(PurposeRuleSet settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        return WriteJson(ToDto(settings));
    }

    /// <summary>
    ///     Deserializes the settings. Returns <see langword="null" /> when the payload is empty or
    ///     malformed, so a corrupt payload can never prevent the plugin from opening. Fields absent
    ///     from an older payload fall back to the built-in defaults, except the rules: an absent
    ///     rules array restores the default rules, while a present (even empty) array is kept — an
    ///     empty list is a deliberate «default value for everything» configuration. A payload written
    ///     before a condition existed gets that rule added: the hatch rule from version 2, the
    ///     sanitary room rule from version 3 and the element name rule from version 5; a sanitary room
    ///     rule saved before its name marker existed gets the default marker; an element name rule
    ///     saved before it became a refinement gets the built-in base-result filter, so the conditions
    ///     keep applying to documents configured earlier. A payload written before version 8 has its
    ///     built-in owner's office condition upgraded to the room pair rule and its wall-based
    ///     non-removable condition replaced with the both-rooms room rule, so the built-in conditions
    ///     change for documents configured earlier too. A payload written before version 9 gets the
    ///     built-in ПУИ condition added, and its saved «Помещения с/у» source reads as the renamed
    ///     «Помещения (имя)» source. A payload written before version 10 gets the built-in ventilation
    ///     chamber condition added. The door filter parameter name comes from the
    ///     payload only from version 7: an older payload uses the built-in default even when it still
    ///     carries the name (the version-6 payload writes none, and older ones may hold the mistyped name
    ///     that silently excluded every door).
    /// </summary>
    public PurposeRuleSet? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            var dto = ReadJson<SettingsDto>(json!);
            if (dto is null) return null;

            var defaults = PurposeRuleSet.CreateDefault();
            var version = dto.Version ?? 0;

            var rules = new List<PurposeRule>();
            if (dto.Rules is null)
            {
                rules.AddRange(defaults.Rules);
            }
            else
            {
                foreach (var ruleDto in dto.Rules)
                {
                    if (ruleDto is null) continue;

                    var source = ParseSource(ruleDto.Source);
                    if (source is null) continue;

                    var parameterName = ruleDto.ParameterName ?? string.Empty;
                    var expectedValue = ruleDto.ExpectedValue ?? string.Empty;
                    var resultValue = ruleDto.ResultValue ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(resultValue)) continue;

                    // Hatch and element name rules have no parameter: only a parameter/room rule needs
                    // one to match. The room name source may match by the room name alone (an empty
                    // expected value) — a mode introduced with the ventilation chamber condition, so an
                    // older payload still drops such half-edited rows instead of matching them by name.
                    var nameOnlyRoomRule = source == RuleSource.RoomsNamed
                        && string.IsNullOrWhiteSpace(expectedValue)
                        && version >= VentNameRuleVersion;
                    if (source != RuleSource.Hatch
                        && source != RuleSource.ElementName
                        && !nameOnlyRoomRule
                        && (string.IsNullOrWhiteSpace(parameterName) || string.IsNullOrWhiteSpace(expectedValue)))
                        continue;

                    // A room name rule saved before the name marker became a rule field has no marker in
                    // the payload: the default sanitary marker keeps that condition working.
                    var nameMarker = ruleDto.NameMarker
                        ?? (source == RuleSource.RoomsNamed ? PurposeRuleSet.DefaultSanitaryNameMarker : string.Empty);

                    // A room rule saved before the match mode became a rule field keeps the mode its
                    // source had: both rooms for the room name source, any room otherwise.
                    var matchMode = ParseMatchMode(ruleDto.RoomsMatchMode) ?? PurposeRule.DefaultMatchModeFor(source.Value);

                    rules.Add(new PurposeRule(
                        source.Value,
                        parameterName,
                        expectedValue,
                        resultValue,
                        nameMarker,
                        matchMode,
                        ruleDto.BaseResultFilter ?? string.Empty));
                }
            }

            var hasSavedRules = dto.Rules is { Count: > 0 };

            // A payload written before the hatch condition existed gets the built-in hatch rule
            // prepended once, so the new condition applies to documents configured earlier. The check
            // uses the payload's list, not the parsed one: a legacy list of half-edited rows parses to
            // nothing and must still be migrated. An empty saved list stays empty — «default value for
            // everything» is a deliberate choice.
            if (version < HatchRuleVersion && hasSavedRules && rules.All(rule => rule.Source != RuleSource.Hatch))
            {
                var hatchRule = defaults.Rules.First(rule => rule.Source == RuleSource.Hatch);
                rules.Insert(0, hatchRule);
            }

            // A payload written before the element name condition existed gets the built-in rule
            // appended: it is a refinement, so it is checked after the base result is known.
            if (version < ElementNameRuleVersion && hasSavedRules
                && rules.All(rule => rule.Source != RuleSource.ElementName))
            {
                var elementNameRule = defaults.Rules.First(rule => rule.Source == RuleSource.ElementName);
                rules.Add(elementNameRule);
            }

            // An element name rule saved before refinements existed was a base rule and would override
            // any door with a matching name. The built-in glass rule becomes a refinement of the
            // owner's office / service rooms results; other element name rules stay as the user saved
            // them.
            if (version < ElementNameRefinementVersion) UpgradeElementNameRefinements(rules, defaults);

            // A payload written before the sanitary room condition existed gets the built-in rule
            // placed right after the «Собственник (офис)» rule of its configuration.
            if (version < SanitaryRuleVersion && hasSavedRules && rules.All(rule => rule.Source != RuleSource.RoomsNamed))
            {
                var sanitaryRule = defaults.Rules.First(rule =>
                    rule.Source == RuleSource.RoomsNamed
                    && string.Equals(rule.ResultValue, "МОП (кабинки с/у)", StringComparison.Ordinal));
                rules.Insert(SanitaryRuleIndex(rules), sanitaryRule);
            }

            // A payload written before the built-in owner conditions changed gets them upgraded: the
            // wall-based non-removable rule is gone and the owner's office / non-removable conditions
            // read the adjacent rooms.
            if (version < OwnerOfficeConditionsVersion && hasSavedRules) UpgradeOwnerOfficeConditions(rules, defaults);

            // A payload written before the ПУИ condition existed gets it added: a room that is a common
            // area by assignment but a cleaning equipment room by name is a service room.
            if (version < MopNameRuleVersion && hasSavedRules) AddMopNameRule(rules, defaults);

            // A payload written before the ventilation chamber condition existed gets it added: a room
            // whose name marks a technical room is «Технические помещения» whatever its assignment.
            if (version < VentNameRuleVersion && hasSavedRules) AddVentNameRule(rules, defaults);

            return new PurposeRuleSet(
                dto.TargetParameterName ?? defaults.TargetParameterName,
                ParseFilterMode(dto.DoorFilterMode) ?? defaults.DoorFilterMode,
                dto.DoorFilterValue ?? defaults.DoorFilterValue,
                dto.DefaultResult ?? defaults.DefaultResult,
                rules,
                dto.RoomNameParameterName ?? defaults.RoomNameParameterName,
                version >= DoorFilterParameterVersion ? dto.DoorFilterParameterName : null);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Converts the element name rule of the built-in glass condition into a refinement: its base
    ///     filter is filled with the default results, so a glass door gets the vitrage value only where
    ///     the regular conditions produced an owner's office or service rooms result. Other element
    ///     name rules stay untouched.
    /// </summary>
    private static void UpgradeElementNameRefinements(List<PurposeRule> rules, PurposeRuleSet defaults)
    {
        var glassRule = defaults.Rules.First(rule => rule.Source == RuleSource.ElementName);

        for (var index = 0; index < rules.Count; index++)
        {
            var rule = rules[index];
            if (rule.Source != RuleSource.ElementName) continue;
            if (!string.IsNullOrWhiteSpace(rule.BaseResultFilter)) continue;
            if (!string.Equals(rule.ResultValue.Trim(), glassRule.ResultValue, StringComparison.Ordinal)) continue;

            rules[index] = new PurposeRule(
                rule.Source,
                rule.ParameterName,
                rule.ExpectedValue,
                rule.ResultValue,
                rule.NameMarker,
                rule.MatchMode,
                glassRule.BaseResultFilter);
        }
    }

    /// <summary>
    ///     Upgrades the built-in owner's office and non-removable conditions of an older payload: the
    ///     owner's office room rule (any adjacent room with the owner's office value) becomes the room
    ///     pair rule (an owner's office next to a common area), the wall-based non-removable rule is
    ///     replaced with the both-rooms room rule, and the two owner conditions end up next to each
    ///     other — the order the default configuration uses. The room parameter is carried over from the
    ///     saved rules, so a configuration that renamed the argument keeps working. Only the exact
    ///     built-in rules are recognized: a rule the user edited is left alone, a condition the user
    ///     deleted is not restored (except that the old wall rule is replaced, not dropped, when it is
    ///     the only one present), and a configuration with neither built-in condition is not touched.
    /// </summary>
    private static void UpgradeOwnerOfficeConditions(List<PurposeRule> rules, PurposeRuleSet defaults)
    {
        var ownerOfficeIndex = rules.FindIndex(IsBuiltInOwnerOfficeRule);
        var wallRuleIndex = rules.FindIndex(IsBuiltInWallNonRemovableRule);

        if (ownerOfficeIndex < 0 && wallRuleIndex < 0) return;

        var builtInRoomParameterName = ownerOfficeIndex >= 0
            ? rules[ownerOfficeIndex].ParameterName
            : RoomParameterNameOf(rules);

        PurposeRule? pairRule = null;
        if (ownerOfficeIndex >= 0)
        {
            var defaultPairRule = defaults.Rules.First(rule => rule.Source == RuleSource.RoomsPair);
            pairRule = new PurposeRule(
                defaultPairRule.Source,
                builtInRoomParameterName,
                defaultPairRule.ExpectedValue,
                rules[ownerOfficeIndex].ResultValue,
                defaultPairRule.NameMarker,
                defaultPairRule.MatchMode);
            rules[ownerOfficeIndex] = pairRule;
        }

        // The old wall condition is the one being replaced. When the user deleted it earlier, it stays
        // deleted — unless its replacement is already configured as the user's own room rule.
        if (wallRuleIndex < 0) return;

        var nonRemovableRule = NonRemovableRule(defaults, builtInRoomParameterName);
        if (rules.Any(IsNonRemovableRoomRule))
        {
            rules.RemoveAt(wallRuleIndex);
            return;
        }

        if (pairRule is null)
        {
            // Only the old wall condition is present: its replacement keeps the saved position, so a
            // custom rule order is not rearranged.
            rules[wallRuleIndex] = nonRemovableRule;
            return;
        }

        rules.RemoveAt(wallRuleIndex);
        // The pair rule moved left when a wall rule above it was removed: find it by identity instead
        // of keeping the stale index.
        rules.Insert(rules.IndexOf(pairRule) + 1, nonRemovableRule);
    }

    /// <summary>
    ///     The rooms' parameter the saved room rules read; the room parameter the built-in rules use
    ///     when the configuration has no room rule.
    /// </summary>
    private static string RoomParameterNameOf(List<PurposeRule> rules)
    {
        foreach (var rule in rules)
        {
            if (rule.Source is not (RuleSource.Rooms or RuleSource.RoomsPair or RuleSource.RoomsNamed)) continue;
            if (!string.IsNullOrWhiteSpace(rule.ParameterName)) return rule.ParameterName;
        }

        return PurposeRuleSet.DefaultRoomAssignmentParameterName;
    }

    /// <summary>Whether the rule is the old built-in owner's office room condition.</summary>
    private static bool IsBuiltInOwnerOfficeRule(PurposeRule rule) =>
        rule.Source == RuleSource.Rooms
        && rule.BaseResultFilter.Length == 0
        && rule.MatchMode == RoomsMatchMode.Any
        && string.Equals(rule.ExpectedValue.Trim(), OwnerOfficeValue, StringComparison.Ordinal)
        && string.Equals(rule.ResultValue.Trim(), OwnerOfficeValue, StringComparison.Ordinal);

    /// <summary>Whether the rule is the old built-in wall-based non-removable condition.</summary>
    private static bool IsBuiltInWallNonRemovableRule(PurposeRule rule) =>
        rule.Source == RuleSource.WallHost
        && rule.BaseResultFilter.Length == 0
        && string.Equals(rule.ParameterName.Trim(), PurposeRuleSet.DefaultDoorFilterParameterName, StringComparison.Ordinal)
        && string.Equals(rule.ExpectedValue.Trim(), NonRemovableWallCode, StringComparison.Ordinal)
        && string.Equals(rule.ResultValue.Trim(), PurposeRuleSet.DefaultNonRemovableValue, StringComparison.Ordinal);

    /// <summary>Whether the payload already carries the both-rooms non-removable room condition.</summary>
    private static bool IsNonRemovableRoomRule(PurposeRule rule) =>
        rule.Source == RuleSource.Rooms
        && rule.BaseResultFilter.Length == 0
        && rule.MatchMode == RoomsMatchMode.All
        && string.Equals(rule.ExpectedValue.Trim(), OwnerOfficeValue, StringComparison.Ordinal)
        && string.Equals(rule.ResultValue.Trim(), PurposeRuleSet.DefaultNonRemovableValue, StringComparison.Ordinal);

    /// <summary>The built-in both-rooms non-removable rule, reading the saved room parameter.</summary>
    private static PurposeRule NonRemovableRule(PurposeRuleSet defaults, string roomParameterName)
    {
        var defaultRule = defaults.Rules.First(rule =>
            rule.Source == RuleSource.Rooms
            && string.Equals(rule.ResultValue, PurposeRuleSet.DefaultNonRemovableValue, StringComparison.Ordinal));

        return new PurposeRule(
            defaultRule.Source,
            string.IsNullOrWhiteSpace(roomParameterName)
                ? PurposeRuleSet.DefaultRoomAssignmentParameterName
                : roomParameterName,
            defaultRule.ExpectedValue,
            defaultRule.ResultValue,
            defaultRule.NameMarker,
            defaultRule.MatchMode);
    }

    /// <summary>
    ///     Adds the built-in ПУИ condition to a payload written before it existed: a room that is a
    ///     common area by assignment («МОП») but a cleaning equipment room by name («ПУИ») marks the door
    ///     as «Служебные помещения». The rule is placed next to the service/technical conditions — it
    ///     must run before the owner's office conditions, otherwise a door between an owner's office and
    ///     a ПУИ room would be taken for the owner's office one. The room parameter is the saved one, so
    ///     a configuration that renamed the argument keeps working; a configuration that already has
    ///     such a rule keeps it.
    /// </summary>
    private static void AddMopNameRule(List<PurposeRule> rules, PurposeRuleSet defaults)
    {
        if (rules.Any(IsServiceRoomNameRule)) return;

        var defaultRule = defaults.Rules.First(rule =>
            rule.Source == RuleSource.RoomsNamed
            && string.Equals(rule.ResultValue, ServiceRoomsValue, StringComparison.Ordinal));

        rules.Insert(
            RoomNameRuleIndex(rules),
            new PurposeRule(
                defaultRule.Source,
                RoomParameterNameOf(rules),
                defaultRule.ExpectedValue,
                defaultRule.ResultValue,
                defaultRule.NameMarker,
                defaultRule.MatchMode));
    }

    /// <summary>Whether the payload already carries a room name rule that gives a service room result.</summary>
    private static bool IsServiceRoomNameRule(PurposeRule rule) =>
        rule.Source == RuleSource.RoomsNamed
        && rule.BaseResultFilter.Length == 0
        && string.Equals(rule.ResultValue.Trim(), ServiceRoomsValue, StringComparison.Ordinal);

    /// <summary>
    ///     Adds the built-in ventilation chamber condition to a payload written before it existed: a room
    ///     whose name contains «Венткамера» marks the door as «Технические помещения» whatever the room
    ///     assignment is. The rule is placed right after the ПУИ condition — before the owner's office
    ///     conditions, so a door between an owner's office and a ventilation chamber is technical. The
    ///     room parameter is the saved one, so a configuration that renamed the argument keeps working;
    ///     a configuration that already has such a rule keeps it.
    /// </summary>
    private static void AddVentNameRule(List<PurposeRule> rules, PurposeRuleSet defaults)
    {
        if (rules.Any(IsVentNameRule)) return;

        var defaultRule = defaults.Rules.First(rule =>
            rule.Source == RuleSource.RoomsNamed
            && string.Equals(rule.NameMarker, PurposeRuleSet.DefaultVentNameMarker, StringComparison.Ordinal));

        rules.Insert(
            VentNameRuleIndex(rules),
            new PurposeRule(
                defaultRule.Source,
                RoomParameterNameOf(rules),
                defaultRule.ExpectedValue,
                defaultRule.ResultValue,
                defaultRule.NameMarker,
                defaultRule.MatchMode));
    }

    /// <summary>Whether the payload already carries the built-in ventilation chamber condition.</summary>
    private static bool IsVentNameRule(PurposeRule rule) =>
        rule.Source == RuleSource.RoomsNamed
        && rule.BaseResultFilter.Length == 0
        && string.Equals(rule.ResultValue.Trim(), TechnicalRoomsValue, StringComparison.Ordinal)
        && rule.NameMarker.IndexOf(PurposeRuleSet.DefaultVentNameMarker, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>
    ///     The position of the ventilation chamber rule: right after the ПУИ condition (a name-based
    ///     room condition), otherwise where that condition would be placed.
    /// </summary>
    private static int VentNameRuleIndex(List<PurposeRule> rules)
    {
        var puiIndex = rules.FindLastIndex(IsServiceRoomNameRule);
        return puiIndex >= 0 ? puiIndex + 1 : RoomNameRuleIndex(rules);
    }

    /// <summary>
    ///     The position of a name-based room condition: right after the last built-in technical/service
    ///     room condition, so it runs before the owner's office conditions; before the owner's office
    ///     conditions when neither is present; before the first refinement (so a base rule never lands
    ///     after the refinements it is resolved against) or at the end of the list otherwise.
    /// </summary>
    private static int RoomNameRuleIndex(List<PurposeRule> rules)
    {
        var lastTechnical = rules.FindLastIndex(rule => IsBuiltInRoomsResult(rule, TechnicalRoomsValue));
        if (lastTechnical >= 0) return lastTechnical + 1;

        var lastService = rules.FindLastIndex(rule => IsBuiltInRoomsResult(rule, ServiceRoomsValue));
        if (lastService >= 0) return lastService + 1;

        var firstOwnerCondition = rules.FindIndex(IsOwnerConditionRule);
        if (firstOwnerCondition >= 0) return firstOwnerCondition;

        var firstRefinement = rules.FindIndex(rule => rule.BaseResultFilter.Length > 0);
        return firstRefinement >= 0 ? firstRefinement : rules.Count;
    }

    /// <summary>Whether the rule is a built-in room condition with the given result.</summary>
    private static bool IsBuiltInRoomsResult(PurposeRule rule, string resultValue) =>
        rule.Source == RuleSource.Rooms
        && rule.BaseResultFilter.Length == 0
        && string.Equals(rule.ResultValue.Trim(), resultValue, StringComparison.Ordinal);

    /// <summary>Whether the rule is one of the owner's office conditions.</summary>
    private static bool IsOwnerConditionRule(PurposeRule rule) =>
        rule.BaseResultFilter.Length == 0
        && (string.Equals(rule.ResultValue.Trim(), OwnerOfficeValue, StringComparison.Ordinal)
            || string.Equals(rule.ResultValue.Trim(), PurposeRuleSet.DefaultNonRemovableValue, StringComparison.Ordinal));

    /// <summary>
    ///     The position of the sanitary rule: right after the last «Собственник (офис)» room rule; the
    ///     end of the list when the configuration has no such rule.
    /// </summary>
    private static int SanitaryRuleIndex(List<PurposeRule> rules)
    {
        var ownerOfficeIndex = rules.FindLastIndex(rule =>
            rule.Source == RuleSource.Rooms
            && string.Equals(rule.ExpectedValue.Trim(), OwnerOfficeValue, StringComparison.Ordinal));

        return ownerOfficeIndex >= 0 ? ownerOfficeIndex + 1 : rules.Count;
    }

    private static RuleSource? ParseSource(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        // The room name source was called «sanitary» before it stopped being sanitary-only: a payload
        // saved by an older version still carries the old name.
        if (string.Equals(text, LegacySanitarySourceName, StringComparison.OrdinalIgnoreCase))
            return RuleSource.RoomsNamed;

        return Enum.TryParse(text, true, out RuleSource source) ? source : (RuleSource?)null;
    }

    private static RoomsMatchMode? ParseMatchMode(string? text) =>
        Enum.TryParse(text, true, out RoomsMatchMode mode) ? mode : (RoomsMatchMode?)null;

    private static DoorFilterMode? ParseFilterMode(string? text) =>
        Enum.TryParse(text, true, out DoorFilterMode mode) ? mode : (DoorFilterMode?)null;

    private static string WriteJson<T>(T value)
    {
        var serializer = new DataContractJsonSerializer(typeof(T));
        using var stream = new MemoryStream();
        serializer.WriteObject(stream, value);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static T? ReadJson<T>(string json) where T : class
    {
        var serializer = new DataContractJsonSerializer(typeof(T));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return serializer.ReadObject(stream) as T;
    }

    private static SettingsDto ToDto(PurposeRuleSet settings)
    {
        return new SettingsDto
        {
            Version = CurrentVersion,
            TargetParameterName = settings.TargetParameterName,
            DoorFilterParameterName = settings.DoorFilterParameterName,
            DoorFilterMode = settings.DoorFilterMode.ToString(),
            DoorFilterValue = settings.DoorFilterValue,
            DefaultResult = settings.DefaultResult,
            RoomNameParameterName = settings.RoomNameParameterName,
            Rules = settings.Rules.Select(rule => new RuleDto
            {
                Source = rule.Source.ToString(),
                ParameterName = rule.ParameterName,
                ExpectedValue = rule.ExpectedValue,
                ResultValue = rule.ResultValue,
                NameMarker = rule.NameMarker,
                RoomsMatchMode = rule.MatchMode.ToString(),
                BaseResultFilter = rule.BaseResultFilter
            }).ToList()
        };
    }

    public sealed class SettingsDto
    {
        public int? Version { get; set; }
        public string? TargetParameterName { get; set; }
        public string? DoorFilterParameterName { get; set; }
        public string? DoorFilterMode { get; set; }
        public string? DoorFilterValue { get; set; }
        public string? DefaultResult { get; set; }
        public string? RoomNameParameterName { get; set; }
        public List<RuleDto>? Rules { get; set; }
    }

    public sealed class RuleDto
    {
        public string? Source { get; set; }
        public string? ParameterName { get; set; }
        public string? ExpectedValue { get; set; }
        public string? ResultValue { get; set; }
        public string? NameMarker { get; set; }
        public string? RoomsMatchMode { get; set; }
        public string? BaseResultFilter { get; set; }
    }
}
