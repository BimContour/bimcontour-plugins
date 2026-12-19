using BimContour.Revit.RoomPurpose.Core.Rules;
using BimContour.Revit.RoomPurpose.Core.Serialization;

namespace BimContour.Revit.RoomPurpose.Core.Tests;

public sealed class SettingsSerializerTests
{
    [Test]
    public async Task RoundTrip_PreservesSettings()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.Equals,
            "ДГ 21-9",
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.Hatch, string.Empty, string.Empty, "Технические помещения"),
                new PurposeRule(RuleSource.WallHost, "Код по классификатору", "09.02.04", "Собственник (невозвод.)"),
                new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Служебные помещения", "Служебные помещения")
            });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TargetParameterName).IsEqualTo("Demo_Тип помещения");
        await Assert.That(restored.DoorFilterParameterName).IsEqualTo(PurposeRuleSet.DefaultDoorFilterParameterName);
        await Assert.That(restored.DoorFilterMode).IsEqualTo(DoorFilterMode.Equals);
        await Assert.That(restored.DoorFilterValue).IsEqualTo("ДГ 21-9");
        await Assert.That(restored.DefaultResult).IsEqualTo("МОП");
        await Assert.That(restored.RoomNameParameterName).IsEqualTo("Имя");
        await Assert.That(restored.Rules.Count).IsEqualTo(3);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[0].ParameterName).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[0].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.WallHost);
        await Assert.That(restored.Rules[1].ParameterName).IsEqualTo("Код по классификатору");
        await Assert.That(restored.Rules[1].ExpectedValue).IsEqualTo("09.02.04");
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[2].MatchMode).IsEqualTo(RoomsMatchMode.Any);
    }

    [Test]
    public async Task RoundTrip_CurrentVersion_DoesNotMigrate()
    {
        // The serializer stamps the current payload version, so its own output is never migrated: a
        // rule list without the hatch rule stays as the user configured it.
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[] { new PurposeRule(RuleSource.WallHost, "Код по классификатору", "09.02.04", "Собственник (невозвод.)") });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.WallHost);
    }

    [Test]
    public async Task Serialize_WritesCurrentVersion()
    {
        var serializer = new SettingsSerializer();

        var payload = serializer.Serialize(PurposeRuleSet.CreateDefault());

        await Assert.That(payload).Contains("\"Version\":10");
    }

    [Test]
    public async Task Serialize_WritesDoorFilterParameterName()
    {
        // The filter parameter name is a per-document setting again: the payload carries it, so a
        // model that keeps the code in another parameter keeps working.
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            Array.Empty<PurposeRule>(),
            doorFilterParameterName: "Код по типоразмеру");

        var payload = new SettingsSerializer().Serialize(settings);

        await Assert.That(PurposeRuleSet.DefaultDoorFilterParameterName).IsEqualTo("Код по классификатору");
        await Assert.That(payload).Contains("\"DoorFilterParameterName\":\"Код по типоразмеру\"");
    }

    [Test]
    public async Task RoundTrip_PreservesDoorFilterParameterName()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            Array.Empty<PurposeRule>(),
            doorFilterParameterName: "Код по типоразмеру");

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.DoorFilterParameterName).IsEqualTo("Код по типоразмеру");
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithoutDoorFilterParameterName_UsesDefault()
    {
        // An empty or missing name is never a filter: it falls back to the classifier code.
        var restored = new SettingsSerializer().Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"DoorFilterParameterName\":\"\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.DoorFilterParameterName).IsEqualTo("Код по классификатору");
    }

    [Test]
    public async Task Deserialize_LegacyPayloadWithTypeCodeParameter_UsesClassifierCode()
    {
        // A document configured before the parameter became editable again may still carry the old
        // field: it is ignored instead of rejecting the payload, and the default classifier code is used
        // (the very name in that field is the mistyped one that silently excluded every door).
        var restored = new SettingsSerializer().Deserialize(
            "{\"Version\":6,\"TargetParameterName\":\"Demo_Тип помещения\",\"DoorFilterParameterName\":\"Код по типоразмеру\"," +
            "\"DoorFilterMode\":\"Equals\",\"DoorFilterValue\":\"12.03\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TargetParameterName).IsEqualTo("Demo_Тип помещения");
        await Assert.That(restored.DoorFilterParameterName).IsEqualTo(PurposeRuleSet.DefaultDoorFilterParameterName);
        await Assert.That(restored.DoorFilterMode).IsEqualTo(DoorFilterMode.Equals);
        await Assert.That(restored.DoorFilterValue).IsEqualTo("12.03");
    }

    [Test]
    public async Task Deserialize_Version1Payload_GetsHatchElementNameAndSanitaryRules()
    {
        var serializer = new SettingsSerializer();

        var restored = serializer.Deserialize(
            "{\"Version\":1,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(6);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("B");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[4].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[5].ResultValue).IsEqualTo("МОП (кабинки с/у)");
    }

    [Test]
    public async Task Deserialize_FutureVersionPayloadWithoutHatchRule_KeepsRules()
    {
        var serializer = new SettingsSerializer();

        // A payload from a newer plugin version is the user's configuration: no migration is applied.
        var restored = serializer.Deserialize(
            "{\"Version\":11,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task Deserialize_LegacyPayloadWithOnlyInvalidRules_GetsHatchRule()
    {
        var serializer = new SettingsSerializer();

        // The previous version also saved half-edited rows (the hide flush does not validate), so the
        // migration keys off the payload's list, not off the parsed rules.
        var restored = serializer.Deserialize(
            "{\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(5);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.RoomsNamed);
    }

    [Test]
    public async Task Deserialize_PayloadWithoutRules_AppliesDefaultRules()
    {
        var serializer = new SettingsSerializer();

        // A payload written before the rules existed (or a manually trimmed one): the built-in
        // defaults come back.
        var restored = serializer.Deserialize("{\"TargetParameterName\":\"Demo_Тип помещения\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TargetParameterName).IsEqualTo("Demo_Тип помещения");
        await Assert.That(restored.DoorFilterMode).IsEqualTo(DoorFilterMode.HasValue);
        await Assert.That(restored.DefaultResult).IsEqualTo("МОП");
        await Assert.That(restored.Rules.Count).IsEqualTo(9);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[3].NameMarker).IsEqualTo("ПУИ");
        await Assert.That(restored.Rules[3].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[4].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[4].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules[4].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules[5].ResultValue).IsEqualTo("Собственник (офис)");
        await Assert.That(restored.Rules[6].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[6].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(restored.Rules[6].MatchMode).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(restored.Rules[7].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[7].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[7].NameMarker).IsEqualTo("С/У");
        await Assert.That(restored.Rules[7].MatchMode).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(restored.Rules[8].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[8].ResultValue).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(restored.Rules[8].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
    }

    [Test]
    public async Task Deserialize_Version3PayloadWithSanitaryRuleWithoutMarker_GetsDefaultMarker()
    {
        var serializer = new SettingsSerializer();

        // A payload written before the name marker became a rule field: the default marker keeps the
        // saved sanitary rule working. The missing element name rule is appended after it.
        var restored = serializer.Deserialize(
            "{\"Version\":3,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"RoomsSanitary\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"МОП (кабинки с/у)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(4);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("С/У");
        await Assert.That(restored.Rules[0].MatchMode).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.RoomNameParameterName).IsEqualTo("Имя");
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithSanitaryRule_KeepsCustomSettings()
    {
        var serializer = new SettingsSerializer();

        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"RoomNameParameterName\":\"ИмяПомещения\",\"Rules\":[" +
            "{\"Source\":\"RoomsSanitary\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"МОП (кабинки с/у)\",\"NameMarker\":\"Санузел\",\"RoomsMatchMode\":\"Any\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("Санузел");
        await Assert.That(restored.Rules[0].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        await Assert.That(restored.RoomNameParameterName).IsEqualTo("ИмяПомещения");
    }

    [Test]
    public async Task Deserialize_Version1PayloadWithHatchRule_DoesNotDuplicateIt()
    {
        var serializer = new SettingsSerializer();

        // The hatch rule is already in the payload: the migration must not add a second one.
        var restored = serializer.Deserialize(
            "{\"Version\":1,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(6);
        await Assert.That(restored.Rules.Count(rule => rule.Source == RuleSource.Hatch)).IsEqualTo(1);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("B");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[5].ResultValue).IsEqualTo("МОП (кабинки с/у)");
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithEmptyMarkerAndNameParameter_KeepsEmpty()
    {
        var serializer = new SettingsSerializer();

        // Explicit empty strings are the user's configuration: they must not fall back to defaults.
        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"RoomNameParameterName\":\"\",\"Rules\":[" +
            "{\"Source\":\"RoomsSanitary\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"МОП (кабинки с/у)\",\"NameMarker\":\"\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.RoomNameParameterName).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Deserialize_EmptyRulesArray_IsKeptEmpty()
    {
        var serializer = new SettingsSerializer();

        // An empty array is a deliberate «default value for everything» configuration, not a
        // missing field: it must not be replaced with the default rules.
        var restored = serializer.Deserialize("{\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Deserialize_EmptyOrMalformedPayload_ReturnsNull()
    {
        var serializer = new SettingsSerializer();

        await Assert.That(serializer.Deserialize(string.Empty)).IsNull();
        await Assert.That(serializer.Deserialize("{not json")).IsNull();
    }

    [Test]
    public async Task Deserialize_LegacyPayloadWithoutHatchRule_GetsHatchRulePrefixed()
    {
        var serializer = new SettingsSerializer();

        // A payload written before the hatch condition existed: the rule list has no hatch rule and
        // the payload has no version, so the built-in hatch rule is added in front of the saved ones,
        // the element name rule and the sanitary rule are appended after them.
        var restored = serializer.Deserialize(
            "{\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(6);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("B");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[5].ResultValue).IsEqualTo("МОП (кабинки с/у)");
    }

    [Test]
    public async Task Deserialize_Version2PayloadWithoutSanitaryRule_InsertsItAfterOwnerOfficeRule()
    {
        var serializer = new SettingsSerializer();

        // A payload written before the sanitary room condition existed: the built-in rule is placed
        // after «Собственник (офис)», the position the default configuration uses; the element name
        // refinement is appended to the end.
        var restored = serializer.Deserialize(
            "{\"Version\":2,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Служебные помещения\",\"ResultValue\":\"Служебные помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Технические помещения\",\"ResultValue\":\"Технические помещения\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(8);
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[3].ExpectedValue).IsEqualTo("МОП");
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[3].NameMarker).IsEqualTo("С/У");
        await Assert.That(restored.Rules[3].MatchMode).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(restored.Rules[4].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[5].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[5].NameMarker).IsEqualTo("ПУИ");
        await Assert.That(restored.Rules[6].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[6].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[6].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules[7].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[7].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
    }

    [Test]
    public async Task Deserialize_Version2PayloadWithoutHatchOrSanitaryRules_AppendsSanitaryRule()
    {
        var serializer = new SettingsSerializer();

        // Version 2 already had the hatch condition: a deleted hatch rule stays deleted. The element
        // name refinement and the sanitary rule are appended.
        var restored = serializer.Deserialize(
            "{\"Version\":2,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(5);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("B");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[4].ResultValue).IsEqualTo("МОП (кабинки с/у)");
    }

    [Test]
    public async Task Deserialize_LegacyPayloadWithSanitaryRule_DoesNotDuplicateIt()
    {
        var serializer = new SettingsSerializer();

        var restored = serializer.Deserialize(
            "{\"Version\":2,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"RoomsSanitary\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"МОП (кабинки с/у)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(4);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules.Count(rule => rule.ResultValue == "МОП (кабинки с/у)")).IsEqualTo(1);
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithoutSanitaryRule_KeepsRules()
    {
        var serializer = new SettingsSerializer();

        // A versioned payload is the user's current configuration: a deleted sanitary rule stays
        // deleted.
        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Rooms);
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithoutElementNameRule_KeepsRules()
    {
        var serializer = new SettingsSerializer();

        // The element name rule is part of the current configuration: a deleted rule stays deleted.
        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
    }

    [Test]
    public async Task Deserialize_Version7Payload_UpgradesBuiltInOwnerConditions()
    {
        var serializer = new SettingsSerializer();

        // The payload saved by the previous version with the built-in rules: the owner's office
        // condition becomes the room pair rule, the wall-based non-removable condition becomes the
        // both-rooms rule placed after it, and the service/technical conditions move up to 2 and 3.
        var restored = serializer.Deserialize(
            "{\"Version\":7,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"WallHost\",\"ParameterName\":\"Код по классификатору\",\"ExpectedValue\":\"09.02.04\",\"ResultValue\":\"Собственник (невозвод.)\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Служебные помещения\",\"ResultValue\":\"Служебные помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Технические помещения\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\"}," +
            "{\"Source\":\"RoomsSanitary\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"МОП (кабинки с/у)\",\"NameMarker\":\"С/У\"}," +
            "{\"Source\":\"ElementName\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Собственник (офис) внутренний витраж\",\"NameMarker\":\"стекло; Стеклянная\",\"BaseResultFilter\":\"Собственник (офис); Служебные помещения\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(9);
        await Assert.That(restored.Rules.Count(rule => rule.Source == RuleSource.WallHost)).IsEqualTo(0);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[3].NameMarker).IsEqualTo("ПУИ");
        await Assert.That(restored.Rules[3].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[4].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[4].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules[4].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules[5].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[5].ExpectedValue).IsEqualTo("Собственник (офис)");
        await Assert.That(restored.Rules[5].NameMarker).IsEqualTo("МОП");
        await Assert.That(restored.Rules[5].ResultValue).IsEqualTo("Собственник (офис)");
        await Assert.That(restored.Rules[6].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[6].ExpectedValue).IsEqualTo("Собственник (офис)");
        await Assert.That(restored.Rules[6].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(restored.Rules[6].MatchMode).IsEqualTo(RoomsMatchMode.All);
        await Assert.That(restored.Rules[7].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[7].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[8].Source).IsEqualTo(RuleSource.ElementName);
    }

    [Test]
    public async Task Deserialize_LegacyPayloadWithBuiltInWallRule_PassesFullMigrationChain()
    {
        var serializer = new SettingsSerializer();

        // A version 2 payload with the built-in wall condition: every migration runs on it — the
        // element name refinement and the sanitary rule are added, the wall condition becomes the
        // both-rooms rule next to the owner pair rule, and the ПУИ and ventilation chamber conditions
        // join the service/technical group.
        var restored = serializer.Deserialize(
            "{\"Version\":2,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"WallHost\",\"ParameterName\":\"Код по классификатору\",\"ExpectedValue\":\"09.02.04\",\"ResultValue\":\"Собственник (невозвод.)\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Служебные помещения\",\"ResultValue\":\"Служебные помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Технические помещения\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(9);
        await Assert.That(restored.Rules.Count(rule => rule.Source == RuleSource.WallHost)).IsEqualTo(0);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].NameMarker).IsEqualTo("ПУИ");
        await Assert.That(restored.Rules[4].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules[6].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(restored.Rules[7].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[8].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[8].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
    }

    [Test]
    public async Task Deserialize_Version7PayloadWithoutWallRule_DoesNotRestoreNonRemovableCondition()
    {
        var serializer = new SettingsSerializer();

        // The wall condition was deleted by the user: the upgrade replaces the owner's office rule but
        // does not bring the deleted condition back.
        var restored = serializer.Deserialize(
            "{\"Version\":7,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(4);
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules.All(rule => rule.ResultValue != "Собственник (невозвод.)")).IsTrue();
    }

    [Test]
    public async Task Deserialize_Version7PayloadWithOnlyWallRule_ReplacesItInPlace()
    {
        var serializer = new SettingsSerializer();

        // Only the wall condition is present: its changed room-based replacement keeps the position,
        // so a custom rule order is not rearranged.
        var restored = serializer.Deserialize(
            "{\"Version\":7,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"WallHost\",\"ParameterName\":\"Код по классификатору\",\"ExpectedValue\":\"09.02.04\",\"ResultValue\":\"Собственник (невозвод.)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(4);
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[3].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[3].ExpectedValue).IsEqualTo("Собственник (офис)");
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(restored.Rules[3].MatchMode).IsEqualTo(RoomsMatchMode.All);
    }

    [Test]
    public async Task Deserialize_Version7Payload_KeepsCustomRules()
    {
        var serializer = new SettingsSerializer();

        // A custom owner's office rule (another result) and a custom wall rule (another parameter) are
        // the user's configuration: the upgrade touches neither, and the built-in wall condition is
        // replaced only when it matches exactly.
        var restored = serializer.Deserialize(
            "{\"Version\":7,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Мой тип\"}," +
            "{\"Source\":\"WallHost\",\"ParameterName\":\"Свой код\",\"ExpectedValue\":\"09.02.04\",\"ResultValue\":\"Собственник (невозвод.)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(4);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Мой тип");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.WallHost);
        await Assert.That(restored.Rules[3].ParameterName).IsEqualTo("Свой код");
    }

    [Test]
    public async Task Deserialize_Version7Payload_CarriesSavedRoomParameterName()
    {
        var serializer = new SettingsSerializer();

        // The renamed room parameter keeps working: the upgraded built-in conditions read the parameter
        // the saved room rules use.
        var restored = serializer.Deserialize(
            "{\"Version\":7,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"WallHost\",\"ParameterName\":\"Код по классификатору\",\"ExpectedValue\":\"09.02.04\",\"ResultValue\":\"Собственник (невозвод.)\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение2\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(4);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].ParameterName).IsEqualTo("Demo_Назначение2");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ParameterName).IsEqualTo("Demo_Назначение2");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules[2].ParameterName).IsEqualTo("Demo_Назначение2");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.Rooms);
        await Assert.That(restored.Rules[3].ParameterName).IsEqualTo("Demo_Назначение2");
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Собственник (невозвод.)");
    }

    [Test]
    public async Task Deserialize_Version7PayloadWithExistingNonRemovableRoomRule_DoesNotDuplicateIt()
    {
        var serializer = new SettingsSerializer();

        // The both-rooms condition was already configured by the user as a room rule: the wall rule is
        // dropped, but no second non-removable rule is added.
        var restored = serializer.Deserialize(
            "{\"Version\":7,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"WallHost\",\"ParameterName\":\"Код по классификатору\",\"ExpectedValue\":\"09.02.04\",\"ResultValue\":\"Собственник (невозвод.)\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (невозвод.)\",\"RoomsMatchMode\":\"All\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(4);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules.Count(rule => rule.ResultValue == "Собственник (невозвод.)")).IsEqualTo(1);
        await Assert.That(restored.Rules.Count(rule => rule.Source == RuleSource.WallHost)).IsEqualTo(0);
    }

    [Test]
    public async Task Deserialize_Version8Payload_GetsMopNameRule()
    {
        var serializer = new SettingsSerializer();

        // The payload saved before the ПУИ condition existed: the new room name condition is placed
        // after the technical condition and before the owner's office conditions. The previous version
        // still serialized the room name source under its old «RoomsSanitary» name.
        var restored = serializer.Deserialize(
            "{\"Version\":8,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Служебные помещения\",\"ResultValue\":\"Служебные помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Технические помещения\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"RoomsPair\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\",\"NameMarker\":\"МОП\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (невозвод.)\",\"RoomsMatchMode\":\"All\"}," +
            "{\"Source\":\"RoomsSanitary\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"МОП (кабинки с/у)\",\"NameMarker\":\"С/У\",\"RoomsMatchMode\":\"All\"}," +
            "{\"Source\":\"ElementName\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Собственник (офис) внутренний витраж\",\"NameMarker\":\"стекло; Стеклянная\",\"BaseResultFilter\":\"Собственник (офис); Служебные помещения\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(9);
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[3].ExpectedValue).IsEqualTo("МОП");
        await Assert.That(restored.Rules[3].NameMarker).IsEqualTo("ПУИ");
        await Assert.That(restored.Rules[3].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[4].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules[4].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules[6].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(restored.Rules[7].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[8].Source).IsEqualTo(RuleSource.ElementName);
    }

    [Test]
    public async Task Deserialize_Version9Payload_GetsVentNameRule()
    {
        var serializer = new SettingsSerializer();

        // The payload saved before the ventilation chamber condition existed: the new name-only room
        // condition is placed right after the ПУИ condition, before the owner's office conditions.
        var restored = serializer.Deserialize(
            "{\"Version\":9,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Служебные помещения\",\"ResultValue\":\"Служебные помещения\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Технические помещения\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"RoomsNamed\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"Служебные помещения\",\"NameMarker\":\"ПУИ\",\"RoomsMatchMode\":\"Any\"}," +
            "{\"Source\":\"RoomsPair\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (офис)\",\"NameMarker\":\"МОП\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Собственник (офис)\",\"ResultValue\":\"Собственник (невозвод.)\",\"RoomsMatchMode\":\"All\"}," +
            "{\"Source\":\"RoomsSanitary\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"МОП (кабинки с/у)\",\"NameMarker\":\"С/У\",\"RoomsMatchMode\":\"All\"}," +
            "{\"Source\":\"ElementName\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Собственник (офис) внутренний витраж\",\"NameMarker\":\"стекло; Стеклянная\",\"BaseResultFilter\":\"Собственник (офис); Служебные помещения\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(9);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[4].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[4].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[4].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules[4].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[4].MatchMode).IsEqualTo(RoomsMatchMode.Any);
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules[6].ResultValue).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(restored.Rules[7].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[8].Source).IsEqualTo(RuleSource.ElementName);
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithoutVentNameRule_KeepsRules()
    {
        var serializer = new SettingsSerializer();

        // The ventilation chamber condition is part of the current configuration: a deleted condition
        // stays deleted.
        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("B");
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithNameOnlyRoomRule_KeepsIt()
    {
        var serializer = new SettingsSerializer();

        // A name-only room rule (an empty value) is part of the current payload format: it is kept and
        // stays usable.
        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"RoomsNamed\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\",\"NameMarker\":\"КЛАД\",\"RoomsMatchMode\":\"Any\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("КЛАД");
        await Assert.That(restored.Rules[0].IsUsable).IsTrue();
    }

    [Test]
    public async Task Deserialize_Version9PayloadWithNameOnlyRoomRule_DropsIt()
    {
        var serializer = new SettingsSerializer();

        // The name-only mode did not exist in version 9: such a saved row is treated as half-edited and
        // dropped instead of matching rooms by name alone. The ventilation chamber condition is added
        // by the version 10 migration instead.
        var restored = serializer.Deserialize(
            "{\"Version\":9,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"RoomsNamed\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\",\"NameMarker\":\"КЛАД\",\"RoomsMatchMode\":\"Any\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules.All(rule => rule.NameMarker != "КЛАД")).IsTrue();
    }

    [Test]
    public async Task Deserialize_CurrentVersionPayloadWithoutMopNameRule_KeepsRules()
    {
        var serializer = new SettingsSerializer();

        // The ПУИ condition is part of the current configuration: a deleted condition stays deleted.
        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("B");
    }

    [Test]
    public async Task Deserialize_Version8PayloadWithMopNameRule_DoesNotDuplicateIt()
    {
        var serializer = new SettingsSerializer();

        // A configuration that already has its own service room by name rule keeps it as is.
        var restored = serializer.Deserialize(
            "{\"Version\":8,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"RoomsNamed\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"МОП\",\"ResultValue\":\"Служебные помещения\",\"NameMarker\":\"КЛАД\",\"RoomsMatchMode\":\"Any\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(2);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("КЛАД");
        await Assert.That(restored.Rules[1].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules.Count(rule => rule.NameMarker == "КЛАД")).IsEqualTo(1);
    }

    [Test]
    public async Task RoundTrip_PreservesMopNameRule()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(
                    RuleSource.RoomsNamed,
                    "Demo_Назначение",
                    "МОП",
                    "Служебные помещения",
                    "ПУИ",
                    RoomsMatchMode.Any)
            });

        var payload = serializer.Serialize(settings);
        var restored = serializer.Deserialize(payload);

        await Assert.That(payload).Contains("RoomsNamed");
        await Assert.That(payload.Contains("RoomsSanitary")).IsFalse();
        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[0].ExpectedValue).IsEqualTo("МОП");
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("ПУИ");
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[0].MatchMode).IsEqualTo(RoomsMatchMode.Any);
    }

    [Test]
    public async Task RoundTrip_PreservesNameOnlyRoomRule()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(
                    RuleSource.RoomsNamed,
                    "Demo_Назначение",
                    string.Empty,
                    "Технические помещения",
                    "Венткамера",
                    RoomsMatchMode.Any)
            });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("Венткамера");
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[0].IsUsable).IsTrue();
    }

    [Test]
    public async Task RoundTrip_PreservesRoomPairRule()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(RuleSource.RoomsPair, "Demo_Назначение", "Собственник (офис)", "Собственник (офис)", "МОП")
            });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(restored.Rules[0].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[0].ExpectedValue).IsEqualTo("Собственник (офис)");
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("МОП");
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Собственник (офис)");
    }

    [Test]
    public async Task Deserialize_Version4PayloadWithoutElementNameRule_GetsRefinementAtEnd()
    {
        var serializer = new SettingsSerializer();

        // A payload written before the element name condition existed: the refinement is appended. The
        // wall rule is a custom one (a different code), so the version 8 condition upgrade leaves it.
        var restored = serializer.Deserialize(
            "{\"Version\":4,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}," +
            "{\"Source\":\"WallHost\",\"ParameterName\":\"Код по классификатору\",\"ExpectedValue\":\"01.02.03\",\"ResultValue\":\"Собственник (невозвод.)\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(5);
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.WallHost);
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[4].NameMarker).IsEqualTo("стекло; Стеклянная");
        await Assert.That(restored.Rules[4].ResultValue).IsEqualTo("Собственник (офис) внутренний витраж");
        await Assert.That(restored.Rules[4].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
    }

    [Test]
    public async Task Deserialize_Version4PayloadWithElementNameRule_DoesNotDuplicateIt()
    {
        var serializer = new SettingsSerializer();

        var restored = serializer.Deserialize(
            "{\"Version\":4,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"ElementName\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Витраж\",\"NameMarker\":\"витраж\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(3);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("витраж");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
    }

    [Test]
    public async Task Deserialize_Version5PayloadWithGlassRule_GetsRefinementFilter()
    {
        var serializer = new SettingsSerializer();

        // A payload written before refinements existed saved the glass rule as a base rule; it becomes
        // a refinement of the owner's office / service rooms results.
        var restored = serializer.Deserialize(
            "{\"Version\":5,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"ElementName\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Собственник (офис) внутренний витраж\",\"NameMarker\":\"стекло; Стеклянная\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(3);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[2].NameMarker).IsEqualTo("стекло; Стеклянная");
        await Assert.That(restored.Rules[2].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
    }

    [Test]
    public async Task Deserialize_Version5PayloadWithCustomElementNameRule_KeepsItBase()
    {
        var serializer = new SettingsSerializer();

        // Only the built-in glass rule becomes a refinement; a custom element name rule stays as the
        // user saved it.
        var restored = serializer.Deserialize(
            "{\"Version\":5,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"ElementName\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Витраж\",\"NameMarker\":\"витраж\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(3);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[0].BaseResultFilter).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[1].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Технические помещения");
    }

    [Test]
    public async Task Deserialize_HatchRuleWithoutParameter_IsKept()
    {
        var serializer = new SettingsSerializer();

        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"Hatch\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Технические помещения\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[0].ParameterName).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[0].ExpectedValue).IsEqualTo(string.Empty);
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Технические помещения");
    }

    [Test]
    public async Task RoundTrip_PreservesElementNameRefinement()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[]
            {
                new PurposeRule(
                    RuleSource.ElementName,
                    string.Empty,
                    string.Empty,
                    "Собственник (офис) внутренний витраж",
                    "витраж; шпрос",
                    baseResultFilter: "Собственник (офис); Служебные помещения")
            });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("витраж; шпрос");
        await Assert.That(restored.Rules[0].BaseResultFilter).IsEqualTo("Собственник (офис); Служебные помещения");
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("Собственник (офис) внутренний витраж");
    }

    [Test]
    public async Task RoundTrip_PreservesSanitaryRule()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
            string.Empty,
            "МОП",
            new[] { new PurposeRule(RuleSource.RoomsNamed, "Demo_Назначение", "МОП", "МОП (кабинки с/у)", "Санузел") });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[0].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[0].ExpectedValue).IsEqualTo("МОП");
        await Assert.That(restored.Rules[0].ResultValue).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(restored.Rules[0].NameMarker).IsEqualTo("Санузел");
        await Assert.That(restored.Rules[0].MatchMode).IsEqualTo(RoomsMatchMode.All);
    }

    [Test]
    public async Task RoundTrip_PreservesRoomsMatchModeAndNameParameter()
    {
        var serializer = new SettingsSerializer();
        var settings = new PurposeRuleSet(
            "Demo_Тип помещения",
            DoorFilterMode.HasValue,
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
            },
            "ИмяПомещения");

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.RoomNameParameterName).IsEqualTo("ИмяПомещения");
        await Assert.That(restored.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].MatchMode).IsEqualTo(RoomsMatchMode.All);
    }

    [Test]
    public async Task Deserialize_NullAndInvalidRules_AreSkipped()
    {
        var serializer = new SettingsSerializer();

        // The legacy payload gets the built-in hatch rule prefixed and the element name/sanitary rules
        // appended, so the valid room rule sits between them.
        var restored = serializer.Deserialize(
            "{\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[null," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}," +
            "{\"Source\":\"NotASource\",\"ParameterName\":\"P\",\"ExpectedValue\":\"A\",\"ResultValue\":\"B\"}," +
            "{\"Source\":\"Rooms\",\"ParameterName\":\"Demo_Назначение\",\"ExpectedValue\":\"Служебные помещения\",\"ResultValue\":\"Служебные помещения\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(6);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.Hatch);
        await Assert.That(restored.Rules[1].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(restored.Rules[1].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[2].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[2].ResultValue).IsEqualTo("Служебные помещения");
        await Assert.That(restored.Rules[3].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[3].ResultValue).IsEqualTo("Технические помещения");
        await Assert.That(restored.Rules[4].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[5].Source).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(restored.Rules[5].ResultValue).IsEqualTo("МОП (кабинки с/у)");
    }

    [Test]
    public async Task Deserialize_ElementNameRuleWithoutMarker_IsKeptUnusable()
    {
        var serializer = new SettingsSerializer();

        // A half-edited element name rule is kept in the list: the UI shows it and the resolver skips
        // it, so a run never breaks.
        var restored = serializer.Deserialize(
            "{\"Version\":10,\"TargetParameterName\":\"Demo_Тип помещения\",\"Rules\":[" +
            "{\"Source\":\"ElementName\",\"ParameterName\":\"\",\"ExpectedValue\":\"\",\"ResultValue\":\"Витраж\",\"NameMarker\":\"\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].Source).IsEqualTo(RuleSource.ElementName);
        await Assert.That(restored.Rules[0].IsUsable).IsFalse();
    }

    [Test]
    public async Task Deserialize_UnknownFilterMode_FallsBackToDefault()
    {
        var serializer = new SettingsSerializer();

        var restored = serializer.Deserialize(
            "{\"TargetParameterName\":\"Demo_Тип помещения\",\"DoorFilterMode\":\"Sometimes\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.DoorFilterMode).IsEqualTo(DoorFilterMode.HasValue);
    }

    [Test]
    public async Task Deserialize_EmptyDefaultResult_IsPreserved()
    {
        var serializer = new SettingsSerializer();

        // An empty default is deliberate (clear the parameter); it must survive the round trip.
        var restored = serializer.Deserialize(
            "{\"TargetParameterName\":\"Demo_Тип помещения\",\"DefaultResult\":\"\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.DefaultResult).IsEqualTo(string.Empty);
    }
}
