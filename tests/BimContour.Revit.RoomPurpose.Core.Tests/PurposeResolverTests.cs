using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.Core.Tests;

public sealed class PurposeResolverTests
{
    private static PurposeContext Context(string? wallValue = null, params string?[] roomValues) =>
        BuildContext(false, wallValue, roomValues: roomValues);

    private static PurposeContext HatchContext() => BuildContext(true);

    private static PurposeContext ElementNameContext(string? familyName, string? typeName) => new(
        new Dictionary<string, string?>(),
        Array.Empty<PurposeRoom>(),
        familyName,
        typeName,
        false);

    private static PurposeContext BuildContext(
        bool isHatch,
        string? wallValue = null,
        string? familyName = null,
        string? typeName = null,
        params string?[] roomValues) => new(
        new Dictionary<string, string?> { ["Код по классификатору"] = wallValue },
        roomValues.Select(value => Room(null, value)).ToList(),
        familyName,
        typeName,
        isHatch);

    private static PurposeContext SanitaryContext(params (string? Name, string? Assignment)[] rooms) => new(
        new Dictionary<string, string?>(),
        rooms.Select(room => Room(room.Name, room.Assignment)).ToList(),
        null,
        null,
        false);

    private static PurposeRoom Room(string? name, string? assignment) => new(
        name,
        new Dictionary<string, string?> { ["Demo_Назначение"] = assignment });

    [Test]
    public async Task OwnerOfficeCondition_MatchesOwnerOfficeNextToCommonArea()
    {
        // The built-in owner's office condition: one adjacent room is an owner's office, the other a
        // common area — any «МОП…» value the room pair rule lets through.
        var context = Context(wallValue: "01.02.03", "МОП (ЛК)", "Собственник (офис)");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task OwnerOfficeCondition_RequiresACommonAreaOnTheOtherSide()
    {
        // An owner's office next to a room that is not a common area is not «Собственник (офис)».
        var context = Context(wallValue: "01.02.03", "Собственник (офис)", "Коридор");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task OwnerOfficeCondition_RequiresBothRooms()
    {
        var context = Context(wallValue: "01.02.03", "Собственник (офис)");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task NonRemovableCondition_RequiresTwoOwnerOffices()
    {
        // The built-in non-removable condition: both adjacent rooms are owner's offices.
        var context = Context(wallValue: "01.02.03", "Собственник (офис)", "Собственник (офис)");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task MopNameCondition_MatchesCommonAreaRoomNamedPui()
    {
        // The built-in ПУИ condition: a room that is a common area by assignment («МОП») but a cleaning
        // equipment room by name is a service room.
        var context = SanitaryContext(("ПУИ 1", "МОП"), ("Коридор", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task MopNameCondition_IsCaseInsensitive()
    {
        var context = SanitaryContext(("пуи 3", "МОП"), ("Коридор", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task MopNameCondition_RequiresCommonAreaAssignment()
    {
        // The name alone is not enough: a room assigned as an owner's office keeps the owner's office
        // result even when its name contains «ПУИ».
        var context = SanitaryContext(("ПУИ 1", "Собственник (офис)"), ("МОП", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task MopNameCondition_RunsBeforeOwnerOfficeCondition()
    {
        // A door between an owner's office and a ПУИ room is a service room door: the ПУИ condition is
        // checked before the owner's office pair condition.
        var context = SanitaryContext(("ПУИ 1", "МОП"), ("Собственник (офис)", "Собственник (офис)"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task VentNameCondition_MatchesRoomNamedVentChamber()
    {
        // The built-in ventilation chamber condition: the room name marks a technical room.
        var context = SanitaryContext(("Венткамера 1", "МОП"), ("Коридор", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task VentNameCondition_IgnoresAssignment()
    {
        // Unlike the ПУИ condition, the ventilation chamber condition does not check the assignment:
        // the room name alone decides.
        var context = SanitaryContext(("Венткамера", "Собственник (офис)"), ("МОП", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task VentNameCondition_IsCaseInsensitive()
    {
        var context = SanitaryContext(("венткамера 2", "МОП"), ("Коридор", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task VentNameCondition_RunsBeforeOwnerOfficeCondition()
    {
        // A door between an owner's office and a ventilation chamber is technical: the name conditions
        // are checked before the owner's office pair condition.
        var context = SanitaryContext(("Венткамера", "МОП"), ("Собственник (офис)", "Собственник (офис)"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task RoomNameRule_EmptyValue_MatchesByRoomNameAlone()
    {
        // The room name source with an empty expected value reads no parameter: the name alone decides.
        var nameOnly = new PurposeRule(
            RuleSource.RoomsNamed,
            string.Empty,
            string.Empty,
            "Технические помещения",
            "Венткамера",
            matchMode: RoomsMatchMode.Any);
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[] { nameOnly });

        var resolution = PurposeResolver.Resolve(settings, SanitaryContext(("Венткамера", "Любое"), ("Коридор", "МОП")));

        await Assert.That(nameOnly.IsUsable).IsTrue();
        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task RoomNameSource_DefaultsToBothRooms()
    {
        // A new room name rule starts with the strict mode, a regular room rule with the loose one.
        await Assert.That(PurposeRule.DefaultMatchModeFor(RuleSource.RoomsNamed)).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(PurposeRule.DefaultMatchModeFor(RuleSource.Rooms)).IsEqualTo(RoomsMatchMode.Any);
    }

    [Test]
    public async Task WallRule_MatchesFirst_WhenConfiguredBeforeRoomRules()
    {
        // The wall source stays available for custom rules and keeps the «first match wins» order.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.WallHost, "Код по классификатору", "09.02.04", "Собственник (невозвод.)"),
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Служебные помещения", "Служебные помещения")
            });

        var context = Context(wallValue: "09.02.04", "Служебные помещения", "Технические помещения");

        var resolution = PurposeResolver.Resolve(settings, context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.WallHost);
    }

    [Test]
    public async Task RoomRule_FirstMatchingRuleWins()
    {
        // Both rooms match different rules; the first rule in order («Служебные помещения») wins.
        var context = Context(wallValue: "01.02.03", "Технические помещения", "Служебные помещения");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task RoomRule_MatchesAnyRoom()
    {
        // Only the second room matches — the rule still applies.
        var context = Context(wallValue: "01.02.03", "Коридор", "Служебные помещения");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task NoMatch_FallsBackToDefault()
    {
        var context = Context(wallValue: "01.02.03", "Коридор", "Санузел");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task NoWallAndNoRooms_FallsBackToDefault()
    {
        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), PurposeContext.Empty);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task EmptyRoomValue_DoesNotMatch()
    {
        var context = Context(wallValue: "01.02.03", string.Empty, null);

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
    }

    [Test]
    public async Task Values_AreTrimmedBeforeComparison()
    {
        var context = Context(wallValue: " 09.02.04 ", " Служебные помещения ");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
    }

    [Test]
    public async Task HatchRule_MatchesHatchElement()
    {
        // The hatch rule is the first default rule: a hatch resolves before the wall/room rules.
        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), HatchContext());

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Hatch);
    }

    [Test]
    public async Task HatchRule_DoesNotMatchRegularDoor()
    {
        var context = Context(wallValue: "01.02.03", "Служебные помещения");

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task HatchRule_WithOnlyResultValue_IsUsableAndMatches()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[] { new PurposeRule(RuleSource.Hatch, string.Empty, string.Empty, "Технические помещения") });

        var resolution = PurposeResolver.Resolve(settings, HatchContext());

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Hatch);
    }

    [Test]
    public async Task UnusableHatchRule_IsSkipped_AndNextRuleMatches()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                // Half-edited hatch row: no result value — must not shadow the wall rule below.
                new PurposeRule(RuleSource.Hatch, string.Empty, string.Empty, string.Empty),
                new PurposeRule(RuleSource.WallHost, "Код по классификатору", "09.02.04", "Собственник (невозвод.)")
            });

        var resolution = PurposeResolver.Resolve(settings, BuildContext(true, "09.02.04"));

        await Assert.That(resolution.Value).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.WallHost);
    }

    [Test]
    public async Task UnusableRule_IsSkipped_AndNextRuleMatches()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                // Half-edited row: no result value — must not shadow the usable rule below that
                // expects the same room value.
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Служебные помещения", string.Empty),
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Служебные помещения", "Технические помещения")
            });

        var context = Context(wallValue: "01.02.03", "Служебные помещения");

        var resolution = PurposeResolver.Resolve(settings, context);

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
    }

    [Test]
    public async Task CustomRuleOrder_IsRespected()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Технические помещения", "Технические помещения"),
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Служебные помещения", "Служебные помещения")
            });

        var context = Context(wallValue: "01.02.03", "Служебные помещения", "Технические помещения");

        var resolution = PurposeResolver.Resolve(settings, context);

        await Assert.That(resolution.Value).IsEqualTo("Технические помещения");
    }

    [Test]
    public async Task RuleWithUnknownParameterName_DoesNotMatch()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.Rooms, "Demo_Другое_Назначение", "Технические помещения", "Технические помещения")
            });

        var context = Context(wallValue: "01.02.03", "Технические помещения");

        var resolution = PurposeResolver.Resolve(settings, context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
    }

    [Test]
    public async Task HatchElement_MatchesEarlierRule()
    {
        // The common order is respected: a rule placed above the hatch rule wins for a hatch too.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.WallHost, "Код по классификатору", "09.02.04", "Собственник (невозвод.)"),
                new PurposeRule(RuleSource.Hatch, string.Empty, string.Empty, "Технические помещения")
            });

        var resolution = PurposeResolver.Resolve(settings, BuildContext(true, "09.02.04"));

        await Assert.That(resolution.Value).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.WallHost);
    }

    [Test]
    public async Task HatchRule_AfterMatchingRoomRule_Loses()
    {
        // The hatch rule only matches when the walk reaches it: a matching room rule placed above
        // wins.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Служебные помещения", "Служебные помещения"),
                new PurposeRule(RuleSource.Hatch, string.Empty, string.Empty, "Технические помещения")
            });

        var resolution = PurposeResolver.Resolve(settings, BuildContext(true, familyName: null, typeName: null, roomValues: new[] { "Служебные помещения" }));

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task DefaultRuleSet_HasExpectedDefaults()
    {
        var defaults = PurposeRuleSet.CreateDefault();

        await Assert.That(defaults.TargetParameterName).IsEqualTo("Demo_Тип помещения");
        await Assert.That(defaults.DoorFilterParameterName).IsEqualTo("Код по классификатору");
        await Assert.That(defaults.DoorFilterMode).IsEqualTo(DoorFilterMode.HasValue);
        await Assert.That(defaults.DefaultResult).IsEqualTo("МОП");
        await Assert.That(defaults.RoomNameParameterName).IsEqualTo("Имя");
        await Assert.That(defaults.Rules.Count).IsEqualTo(9);
        await Assert.That(defaults.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(defaults.Rules[0].ParameterName).IsEqualTo(string.Empty);
        await Assert.That(defaults.Rules[0].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(defaults.Rules[0].ResultValue).IsEqualTo("Технические помещения");
        // «Служебные помещения» and «Технические помещения» are conditions 2 and 3: the wall-based
        // condition is no longer among the built-in ones.
        await Assert.That(defaults.Rules[1].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(defaults.Rules[1].ExpectedValue).IsEqualTo("Служебные помещения");
        await Assert.That(defaults.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(defaults.Rules[1].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        await Assert.That(defaults.Rules[2].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(defaults.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(defaults.Rules[2].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        // Condition 4: a common area room named after the cleaning equipment room (ПУИ) is a service room.
        await Assert.That(defaults.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(defaults.Rules[3].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(defaults.Rules[3].ExpectedValue).IsEqualTo("МОП");
        await Assert.That(defaults.Rules[3].NameMarker).IsEqualTo("ПУИ");
        await Assert.That(defaults.Rules[3].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(defaults.Rules[3].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        // Condition 5: a ventilation chamber by name is a technical room whatever its assignment.
        await Assert.That(defaults.Rules[4].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(defaults.Rules[4].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(defaults.Rules[4].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(defaults.Rules[4].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(defaults.Rules[4].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        await Assert.That(defaults.Rules[5].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(defaults.Rules[5].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(defaults.Rules[5].ExpectedValue).IsEqualTo("Собственник (офис)");
        await Assert.That(defaults.Rules[5].NameMarker).IsEqualTo("МОП");
        await Assert.That(defaults.Rules[5].ResultValue).IsEqualTo("Собственник (офис)");
        await Assert.That(defaults.Rules[6].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(defaults.Rules[6].ExpectedValue).IsEqualTo("Собственник (офис)");
        await Assert.That(defaults.Rules[6].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(defaults.Rules[6].MatchMode).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(defaults.Rules[7].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(defaults.Rules[7].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(defaults.Rules[7].ExpectedValue).IsEqualTo("МОП");
        await Assert.That(defaults.Rules[7].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(defaults.Rules[7].NameMarker).IsEqualTo("С/У");
        await Assert.That(defaults.Rules[7].MatchMode).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(defaults.Rules[8].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(defaults.Rules[8].NameMarker).IsEqualTo("стекло; Стеклянная");
        await Assert.That(defaults.Rules[8].ResultValue).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(defaults.Rules[8].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
        await Assert.That(defaults.Rules.Count(rule => rule.BaseResultFilter.Length == 0)).IsEqualTo(8);
        await Assert.That(defaults.Rules.Count(rule => rule.Source == RuleSource.WallHost)).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyDoorFilterParameterName_FallsBackToClassifierCode()
    {
        // The parameter name is editable, but an empty field is never a valid filter: the run must not
        // silently exclude every door because the name was cleared.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            Array.Empty<PurposeRule>(),
            doorFilterParameterName: "   ");

        await Assert.That(settings.DoorFilterParameterName)
            .IsEqualTo(PurposeRuleSet.DefaultDoorFilterParameterName);
    }

    [Test]
    public async Task SanitaryRule_MatchesBothSanitaryRoomsWithMopAssignment()
    {
        // Both rooms of the door are sanitary cabins with «Demo_Назначение» = «МОП»: the built-in
        // sanitary rule refines the default value.
        var context = SanitaryContext(("С/У 1", "МОП"), ("С/У 2", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task SanitaryRule_RequiresBothRoomNamesToMarkSanitaryCabin()
    {
        // One side is a corridor: the rule needs both rooms to be sanitary cabins.
        var context = SanitaryContext(("С/У 1", "МОП"), ("Коридор", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task SanitaryRule_RequiresAssignmentInBothRooms()
    {
        // A sanitary cabin name alone is not enough: the rule parameter value must match in both.
        var context = SanitaryContext(("С/У 1", "МОП"), ("С/У 2", "Кабинет"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task SanitaryRule_RequiresTwoRooms()
    {
        // A door with a single readable room is not «both rooms of the door».
        var context = SanitaryContext(("С/У 1", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task SanitaryRule_IsCaseInsensitive()
    {
        var context = SanitaryContext(("с/у 1", "МОП"), ("С/у кабинка", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task SanitaryRule_UnreadableRoomName_DoesNotMatch()
    {
        var context = SanitaryContext((null, "МОП"), ("С/У 2", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task SanitaryRule_LosesToEarlierRoomRule()
    {
        // Rule order is respected: a room rule placed above the sanitary rule wins even when both
        // rooms are sanitary cabins with the matching assignment.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "МОП", "Помещения (МОП)"),
                new PurposeRule(RuleSource.RoomsNamed, "Demo_Назначение", "МОП", "МОП (кабинки с/у)", "С/У")
            });

        var context = SanitaryContext(("С/У 1", "МОП"), ("С/У 2", "МОП"));

        var resolution = PurposeResolver.Resolve(settings, context);

        await Assert.That(resolution.Value).IsEqualTo("Помещения (МОП)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task SanitaryRule_UsesConfiguredNameMarker()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[] { new PurposeRule(RuleSource.RoomsNamed, "Demo_Назначение", "МОП", "МОП (кабинки с/у)", "Санузел") });

        var matching = PurposeResolver.Resolve(
            settings,
            SanitaryContext(("Санузел 1", "МОП"), ("Санузел 2", "МОП")));
        var notMatching = PurposeResolver.Resolve(
            settings,
            SanitaryContext(("С/У 1", "МОП"), ("С/У 2", "МОП")));

        await Assert.That(matching.Value).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(matching.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(notMatching.Value).IsEqualTo("МОП");
        await Assert.That(notMatching.MatchedSource).IsNull();
    }

    [Test]
    public async Task SanitaryRule_WithoutNameMarker_IsSkipped()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[] { new PurposeRule(RuleSource.RoomsNamed, "Demo_Назначение", "МОП", "МОП (кабинки с/у)", string.Empty) });

        var resolution = PurposeResolver.Resolve(settings, SanitaryContext(("С/У 1", "МОП"), ("С/У 2", "МОП")));

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task SanitaryRule_AnyMatchMode_MatchesOneSanitaryRoom()
    {
        // The match mode relaxes the «both rooms» default: one sanitary cabin is enough.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(
                    RuleSource.RoomsNamed,
                    "Demo_Назначение",
                    "МОП",
                    "МОП (кабинки с/у)",
                    "С/У",
                    RoomsMatchMode.Any)
            });

        var resolution = PurposeResolver.Resolve(settings, SanitaryContext(("С/У 1", "МОП"), ("Коридор", "МОП")));

        await Assert.That(resolution.Value).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task RoomRule_AllMatchMode_RequiresEveryRoom()
    {
        // A room rule in the strict mode needs the same value in both rooms.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(
                    RuleSource.Rooms,
                    "Demo_Назначение",
                    "Служебные помещения",
                    "Служебные помещения",
                    matchMode: RoomsMatchMode.All)
            });

        var oneOfTwo = PurposeResolver.Resolve(
            settings,
            Context(wallValue: "01.02.03", "Служебные помещения", "Коридор"));
        var both = PurposeResolver.Resolve(
            settings,
            Context(wallValue: "01.02.03", "Служебные помещения", "Служебные помещения"));

        await Assert.That(oneOfTwo.Value).IsEqualTo("МОП");
        await Assert.That(oneOfTwo.MatchedSource).IsNull();
        await Assert.That(both.Value).IsEqualTo("Служебные помещения");
        await Assert.That(both.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task RoomRule_AllMatchMode_RequiresTwoRooms()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(
                    RuleSource.Rooms,
                    "Demo_Назначение",
                    "Служебные помещения",
                    "Служебные помещения",
                    matchMode: RoomsMatchMode.All)
            });

        var resolution = PurposeResolver.Resolve(settings, Context(wallValue: "01.02.03", "Служебные помещения"));

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task RoomRule_AnyMatchMode_MatchesOneRoom()
    {
        // The loose mode is the historical «Помещения» behavior.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(
                    RuleSource.Rooms,
                    "Demo_Назначение",
                    "Служебные помещения",
                    "Служебные помещения",
                    matchMode: RoomsMatchMode.Any)
            });

        var resolution = PurposeResolver.Resolve(
            settings,
            Context(wallValue: "01.02.03", "Коридор", "Служебные помещения"));

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task RoomPairRule_MatchesOneRoomPerValue()
    {
        var resolution = PurposeResolver.Resolve(
            RoomPairSettings(),
            Context(wallValue: "01.02.03", "Собственник (офис)", "МОП (лобби)"));

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task RoomPairRule_DirectionDoesNotMatter()
    {
        var resolution = PurposeResolver.Resolve(
            RoomPairSettings(),
            Context(wallValue: "01.02.03", "МОП (ЛК)", "Собственник (офис)"));

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task RoomPairRule_MatchesAnyCommonAreaValue()
    {
        // The marker is contained in the value: «МОП (ЛК)» and «МОП (лобби)» pass as well as «МОП».
        var settings = RoomPairSettings();

        var plain = PurposeResolver.Resolve(settings, Context(wallValue: "01.02.03", "Собственник (офис)", "МОП"));
        var lobby = PurposeResolver.Resolve(settings, Context(wallValue: "01.02.03", "МОП (лобби)", "Собственник (офис)"));

        await Assert.That(plain.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(lobby.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task RoomPairRule_RequiresBothTexts()
    {
        var settings = RoomPairSettings();

        var bothOwner = PurposeResolver.Resolve(settings, Context(wallValue: "01.02.03", "Собственник (офис)", "Собственник (офис)"));
        var bothMop = PurposeResolver.Resolve(settings, Context(wallValue: "01.02.03", "МОП", "МОП (ЛК)"));
        var ownerAndCorridor = PurposeResolver.Resolve(settings, Context(wallValue: "01.02.03", "Собственник (офис)", "Коридор"));

        await Assert.That(bothOwner.Value).IsEqualTo("МОП");
        await Assert.That(bothOwner.MatchedSource).IsNull();
        await Assert.That(bothMop.Value).IsEqualTo("МОП");
        await Assert.That(bothMop.MatchedSource).IsNull();
        await Assert.That(ownerAndCorridor.Value).IsEqualTo("МОП");
        await Assert.That(ownerAndCorridor.MatchedSource).IsNull();
    }

    [Test]
    public async Task RoomPairRule_RequiresTwoRooms()
    {
        var resolution = PurposeResolver.Resolve(
            RoomPairSettings(),
            Context(wallValue: "01.02.03", "Собственник (офис)"));

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task RoomPairRule_IsCaseInsensitive()
    {
        var resolution = PurposeResolver.Resolve(
            RoomPairSettings(),
            Context(wallValue: "01.02.03", "собственник (офис)", "моп (лк)"));

        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task RoomPairRule_UsesConfiguredTexts()
    {
        var resolution = PurposeResolver.Resolve(
            RoomPairSettings("Арендатор", "Коридор"),
            Context(wallValue: "01.02.03", "Коридор", "Арендатор"));

        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task RoomPairRule_IsUsableOnlyWithBothTexts()
    {
        var withoutMarker = new PurposeRule(RuleSource.RoomsPair, "Demo_Назначение", "Собственник (офис)", "Собственник (офис)");
        var withMarker = new PurposeRule(RuleSource.RoomsPair, "Demo_Назначение", "Собственник (офис)", "Собственник (офис)", "МОП");

        await Assert.That(withoutMarker.IsUsable).IsFalse();
        await Assert.That(withMarker.IsUsable).IsTrue();
    }

    /// <summary>A rule set with only the built-in room pair condition, for the matching tests.</summary>
    private static PurposeRuleSet RoomPairSettings(string expected = "Собственник (офис)", string marker = "МОП") => new(
        "Demo_Тип помещения",
        DoorFilterMode.HasValue,
        string.Empty,
        "МОП",
        new[]
        {
            new PurposeRule(RuleSource.RoomsPair, "Demo_Назначение", expected, "Собственник (офис)", marker)
        });

    [Test]
    public async Task RoomPairRule_ExpectedValueSupportsAlternatives()
    {
        // The expected value is a text to contain, so several alternatives can be listed via «;».
        var settings = RoomPairSettings("Собственник (офис); Арендатор");

        var resolution = PurposeResolver.Resolve(settings, Context(wallValue: "01.02.03", "Арендатор", "МОП"));

        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task ResolveSingle_RoomPairRuleMatchesItsOwnCondition()
    {
        // The «Назначение» tab runs one rule only: the pair condition applies to a door between an
        // owner's office and a common area, and never to a door between two owner's offices.
        var settings = PurposeRuleSet.CreateDefault();
        var pairRule = settings.Rules.Single(rule => rule.Source == RuleSource.RoomsPair);

        var officeAndMop = PurposeResolver.ResolveSingle(
            settings,
            pairRule,
            SanitaryContext(("Собственник (офис)", "Собственник (офис)"), ("МОП", "МОП")));
        var twoOffices = PurposeResolver.ResolveSingle(
            settings,
            pairRule,
            SanitaryContext(("Собственник (офис)", "Собственник (офис)"), ("Собственник (офис)", "Собственник (офис)")));

        await Assert.That(officeAndMop).IsNotNull();
        await Assert.That(officeAndMop!.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(officeAndMop.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(twoOffices).IsNull();
    }

    [Test]
    public async Task ElementNameRule_RefinesOwnerOfficeResultForGlassDoor()
    {
        var context = BuildContext(
            isHatch: false,
            wallValue: "01.02.03",
            familyName: "Дверь стеклянная",
            roomValues: new[] { "Собственник (офис)", "МОП" });

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.ElementName);
    }

    [Test]
    public async Task ElementNameRule_RefinesServiceRoomsResultForGlassDoor()
    {
        var context = BuildContext(
            isHatch: false,
            wallValue: "01.02.03",
            familyName: "Дверь стеклянная",
            roomValues: new[] { "Служебные помещения" });

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.ElementName);
    }

    [Test]
    public async Task ElementNameRule_DoesNotRefineMopDoor()
    {
        // A glass door in a common area stays МОП: the vitrage is a private case of the office/service
        // results, not a replacement for every glass door.
        var context = BuildContext(
            isHatch: false,
            wallValue: "01.02.03",
            familyName: "Дверь стеклянная",
            roomValues: new[] { "МОП" });

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП");
        await Assert.That(resolution.MatchedSource).IsNull();
    }

    [Test]
    public async Task ElementNameRule_DoesNotRefineOtherBaseResults()
    {
        // A glass door between two owner's offices is «Собственник (невозвод.)»: the refinement
        // applies to the owner's office / service results only.
        var context = BuildContext(
            isHatch: false,
            wallValue: "01.02.03",
            familyName: "Дверь стеклянная",
            roomValues: new[] { "Собственник (офис)", "Собственник (офис)" });

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task ElementNameRule_MatchesTypeName_CaseInsensitive()
    {
        var context = BuildContext(
            isHatch: false,
            wallValue: "01.02.03",
            typeName: "СТЕКЛО 10 мм",
            roomValues: new[] { "Собственник (офис)", "МОП" });

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.ElementName);
    }

    [Test]
    public async Task ElementNameRule_DoesNotMatchOtherNames()
    {
        var context = BuildContext(
            isHatch: false,
            wallValue: "01.02.03",
            familyName: "Дверь металлическая",
            roomValues: new[] { "Собственник (офис)", "МОП" });

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
    }

    [Test]
    public async Task ElementNameRule_UsesConfiguredMarkersAndBaseResults()
    {
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.All,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Собственник (офис)", "Собственник (офис)"),
                new PurposeRule(
                    RuleSource.ElementName,
                    string.Empty,
                    string.Empty,
                    "Собственник (офис) внутренний витраж",
                    "витраж; шпрос",
                    baseResultFilter: "Собственник (офис)")
            });

        var matching = PurposeResolver.Resolve(
            settings,
            BuildContext(false, "01.02.03", "Дверь витражная", null, "Собственник (офис)"));
        var otherName = PurposeResolver.Resolve(
            settings,
            BuildContext(false, "01.02.03", "Дверь стеклянная", null, "Собственник (офис)"));

        await Assert.That(matching.Value).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(matching.MatchedSource).IsEqualTo(RuleSource.ElementName);
        await Assert.That(otherName.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(otherName.MatchedSource).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task ElementNameRule_IsUsableOnlyWithNameMarker()
    {
        var withoutMarker = new PurposeRule(RuleSource.ElementName, string.Empty, string.Empty, "Витраж");
        var withMarker = new PurposeRule(RuleSource.ElementName, string.Empty, string.Empty, "Витраж", "Стеклянная");

        await Assert.That(withoutMarker.IsUsable).IsFalse();
        await Assert.That(withMarker.IsUsable).IsTrue();
    }

    [Test]
    public async Task ResolveSingle_RefinementAppliesOnlyToRefinedBaseResults()
    {
        var settings = PurposeRuleSet.CreateDefault();
        var refinement = settings.Rules.Single(rule => rule.BaseResultFilter.Length > 0);

        var officeDoor = PurposeResolver.ResolveSingle(
            settings,
            refinement,
            BuildContext(false, "01.02.03", "Дверь стеклянная", null, "Собственник (офис)", "МОП"));
        var mopDoor = PurposeResolver.ResolveSingle(
            settings,
            refinement,
            BuildContext(false, "01.02.03", "Дверь стеклянная", null, "МОП"));
        var metalDoor = PurposeResolver.ResolveSingle(
            settings,
            refinement,
            BuildContext(false, "01.02.03", "Дверь металлическая", null, "Собственник (офис)", "МОП"));

        await Assert.That(officeDoor).IsNotNull();
        await Assert.That(officeDoor!.Value).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(mopDoor).IsNull();
        await Assert.That(metalDoor).IsNull();
    }

    [Test]
    public async Task ResolveSingle_BaseRuleMatchesItsOwnConditionOnly()
    {
        var settings = PurposeRuleSet.CreateDefault();
        var hatchRule = settings.Rules[0];

        var hatch = PurposeResolver.ResolveSingle(settings, hatchRule, HatchContext());
        var door = PurposeResolver.ResolveSingle(
            settings,
            hatchRule,
            Context(wallValue: "01.02.03", "Служебные помещения"));

        await Assert.That(hatch).IsNotNull();
        await Assert.That(hatch!.Value).IsEqualTo("Технические помещения");
        await Assert.That(door).IsNull();
    }

    [Test]
    public async Task ResolveSingle_UnusableRuleReturnsNull()
    {
        var settings = PurposeRuleSet.CreateDefault();
        var unusable = new PurposeRule(RuleSource.ElementName, string.Empty, string.Empty, "Витраж");

        var resolution = PurposeResolver.ResolveSingle(
            settings,
            unusable,
            ElementNameContext("Дверь стеклянная", null));

        await Assert.That(resolution).IsNull();
    }

    [Test]
    public async Task SanitaryRule_IsUsableOnlyWithNameMarker()
    {
        var withoutMarker = new PurposeRule(RuleSource.RoomsNamed, "Demo_Назначение", "МОП", "МОП (кабинки с/у)");
        var withMarker = new PurposeRule(
            RuleSource.RoomsNamed,
            "Demo_Назначение",
            "МОП",
            "МОП (кабинки с/у)",
            "С/У");

        await Assert.That(withoutMarker.IsUsable).IsFalse();
        await Assert.That(withMarker.IsUsable).IsTrue();
    }

    [Test]
    public async Task DoorFilter_PassesPerMode()
    {
        await Assert.That(DoorFilter.Passes(null, DoorFilterMode.All, string.Empty)).IsTrue();
        await Assert.That(DoorFilter.Passes("ДГ 21-9", DoorFilterMode.All, string.Empty)).IsTrue();

        await Assert.That(DoorFilter.Passes("ДГ 21-9", DoorFilterMode.HasValue, string.Empty)).IsTrue();
        await Assert.That(DoorFilter.Passes(" ", DoorFilterMode.HasValue, string.Empty)).IsFalse();
        await Assert.That(DoorFilter.Passes(null, DoorFilterMode.HasValue, string.Empty)).IsFalse();
        await Assert.That(DoorFilter.Passes(string.Empty, DoorFilterMode.HasValue, string.Empty)).IsFalse();

        await Assert.That(DoorFilter.Passes("ДГ 21-9", DoorFilterMode.Equals, "ДГ 21-9")).IsTrue();
        await Assert.That(DoorFilter.Passes(" ДГ 21-9 ", DoorFilterMode.Equals, "ДГ 21-9")).IsTrue();
        await Assert.That(DoorFilter.Passes("ДГ 21-10", DoorFilterMode.Equals, "ДГ 21-9")).IsFalse();
        await Assert.That(DoorFilter.Passes(null, DoorFilterMode.Equals, "ДГ 21-9")).IsFalse();
    }
}
