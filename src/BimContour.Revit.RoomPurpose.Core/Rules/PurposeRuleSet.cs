using System;
using System.Collections.Generic;

namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     The fill settings of one document: the element's target parameter, the door filter parameter,
///     mode and value, the rooms' name parameter and the ordered rules. Persisted inside the document
///     itself (Extensible Storage), so every document carries its own settings. The door filter reads
///     <see cref="DoorFilterParameterName" />: the classifier code by default, editable for models that
///     keep the code in another parameter.
/// </summary>
public sealed class PurposeRuleSet
{
    /// <summary>
    ///     The door parameter the filter reads by default — the classifier code. The name stays
    ///     editable, but an empty value always falls back to it, so the run cannot be silently left
    ///     without a filter parameter.
    /// </summary>
    public const string DefaultDoorFilterParameterName = "Код по классификатору";

    /// <summary>The default rooms' parameter the room name rules read the room name from (Revit's «Имя»).</summary>
    public const string DefaultRoomNameParameterName = "Имя";

    /// <summary>The rooms' parameter the built-in room and room pair rules read the assignment from.</summary>
    public const string DefaultRoomAssignmentParameterName = "Demo_Назначение";

    /// <summary>The room assignment value of an owner's office.</summary>
    public const string DefaultOwnerOfficeValue = "Собственник (офис)";

    /// <summary>The room assignment value of a common area; it also covers «МОП (ЛК)» and «МОП (лобби)».</summary>
    public const string DefaultMopValue = "МОП";

    /// <summary>The result of the built-in non-removable condition: a door between two owner's offices.</summary>
    public const string DefaultNonRemovableValue = "Собственник (невозвод.)";

    /// <summary>The marker the built-in sanitary room rule uses.</summary>
    public const string DefaultSanitaryNameMarker = "С/У";

    /// <summary>The room name marker of a cleaning equipment room (ПУИ); such a room is a service room.</summary>
    public const string DefaultMopNameMarker = "ПУИ";

    /// <summary>The room name marker of a ventilation chamber (венткамера); such a room is a technical room.</summary>
    public const string DefaultVentNameMarker = "Венткамера";

    /// <summary>The markers the built-in element name rule (a glass door) uses.</summary>
    public const string DefaultGlassNameMarker = "стекло; Стеклянная";

    /// <summary>The base results the built-in element name rule refines (a private case of both).</summary>
    public const string DefaultGlassBaseResults = "Собственник (офис); Служебные помещения";

    public PurposeRuleSet(
        string targetParameterName,
        DoorFilterMode doorFilterMode,
        string doorFilterValue,
        string defaultResult,
        IReadOnlyList<PurposeRule> rules,
        string roomNameParameterName = DefaultRoomNameParameterName,
        string? doorFilterParameterName = null)
    {
        TargetParameterName = targetParameterName ?? string.Empty;
        DoorFilterMode = doorFilterMode;
        DoorFilterValue = doorFilterValue ?? string.Empty;
        DefaultResult = defaultResult ?? string.Empty;
        Rules = rules ?? throw new ArgumentNullException(nameof(rules));
        RoomNameParameterName = roomNameParameterName ?? string.Empty;
        DoorFilterParameterName = string.IsNullOrWhiteSpace(doorFilterParameterName)
            ? DefaultDoorFilterParameterName
            : doorFilterParameterName!.Trim();
    }

    /// <summary>The element's parameter the result is written to (default «Demo_Тип помещения»).</summary>
    public string TargetParameterName { get; }

    /// <summary>
    ///     The door's parameter the filter reads (default «Код по классификатору»). An empty name falls
    ///     back to <see cref="DefaultDoorFilterParameterName" />, so it is never empty.
    /// </summary>
    public string DoorFilterParameterName { get; }

    public DoorFilterMode DoorFilterMode { get; }

    /// <summary>The value the filter compares against in <see cref="DoorFilterMode.Equals"/> mode.</summary>
    public string DoorFilterValue { get; }

    /// <summary>The value written when no rule matches (default «МОП»).</summary>
    public string DefaultResult { get; }

    /// <summary>
    ///     The rules in evaluation order: the first matching base rule decides the value, then the
    ///     first matching refinement of that value replaces it.
    /// </summary>
    public IReadOnlyList<PurposeRule> Rules { get; }

    /// <summary>
    ///     The rooms' parameter the room name rules read the room name from (default «Имя»); an empty
    ///     value falls back to the built-in Revit room name.
    /// </summary>
    public string RoomNameParameterName { get; }

    /// <summary>
    ///     The built-in defaults. A hatch (family or type name with the word «люк»/«лючок») is
    ///     «Технические помещения» — the hatch rule is first, so it wins for a hatch and is skipped for
    ///     every other element. The rooms' assignment («Demo_Назначение») decides the rest: either room
    ///     «Служебные помещения» / «Технические помещения» gives that value; a room that is a common
    ///     area by assignment but a cleaning equipment room by name («ПУИ») is «Служебные помещения»
    ///     too; a room whose name marks a ventilation chamber («Венткамера») is «Технические помещения»
    ///     whatever its assignment; a door between an owner's office and a common area — one room
    ///     «Собственник (офис)», the other a «МОП…» value («МОП», «МОП (ЛК)», «МОП (лобби)») — is
    ///     «Собственник (офис)»; a door between two owner's offices is «Собственник (невозвод.)»; a
    ///     door whose both adjacent rooms are sanitary cabins (names contain the rule's «С/У» marker)
    ///     with «Demo_Назначение» = «МОП» is «МОП (кабинки с/у)»; everything else is «МОП». A refinement
    ///     comes last: a door whose family or type name contains «стекло» or «Стеклянная» is
    ///     «Собственник (офис) внутренний витраж», but only when the base result is «Собственник
    ///     (офис)» or «Служебные помещения» — it is their private case and never affects a МОП door.
    ///     The door filter applies to doors only: a hatch always takes part in the fill, a door is
    ///     compared by <see cref="DoorFilterParameterName" /> (the classifier code by default) — a door
    ///     without that value does not.
    /// </summary>
    public static PurposeRuleSet CreateDefault() => new(
        "Demo_Тип помещения",
        DoorFilterMode.HasValue,
        string.Empty,
        DefaultMopValue,
        new[]
        {
            new PurposeRule(RuleSource.Hatch, string.Empty, string.Empty, "Технические помещения"),
            new PurposeRule(
                RuleSource.Rooms,
                DefaultRoomAssignmentParameterName,
                "Служебные помещения",
                "Служебные помещения",
                matchMode: RoomsMatchMode.Any),
            new PurposeRule(
                RuleSource.Rooms,
                DefaultRoomAssignmentParameterName,
                "Технические помещения",
                "Технические помещения",
                matchMode: RoomsMatchMode.Any),
            new PurposeRule(
                RuleSource.RoomsNamed,
                DefaultRoomAssignmentParameterName,
                DefaultMopValue,
                "Служебные помещения",
                DefaultMopNameMarker,
                RoomsMatchMode.Any),
            // Name-only room condition: the expected value is empty, so the assignment is not checked.
            new PurposeRule(
                RuleSource.RoomsNamed,
                DefaultRoomAssignmentParameterName,
                string.Empty,
                "Технические помещения",
                DefaultVentNameMarker,
                RoomsMatchMode.Any),
            new PurposeRule(
                RuleSource.RoomsPair,
                DefaultRoomAssignmentParameterName,
                DefaultOwnerOfficeValue,
                DefaultOwnerOfficeValue,
                DefaultMopValue),
            new PurposeRule(
                RuleSource.Rooms,
                DefaultRoomAssignmentParameterName,
                DefaultOwnerOfficeValue,
                DefaultNonRemovableValue,
                matchMode: RoomsMatchMode.All),
            new PurposeRule(
                RuleSource.RoomsNamed,
                DefaultRoomAssignmentParameterName,
                DefaultMopValue,
                "МОП (кабинки с/у)",
                DefaultSanitaryNameMarker,
                RoomsMatchMode.All),
            new PurposeRule(
                RuleSource.ElementName,
                string.Empty,
                string.Empty,
                "Собственник (офис) внутренний витраж",
                DefaultGlassNameMarker,
                baseResultFilter: DefaultGlassBaseResults)
        },
        doorFilterParameterName: DefaultDoorFilterParameterName);
}
