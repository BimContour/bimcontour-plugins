using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.Core.Tests;

/// <summary>
///     The room rules of a door whose adjacent rooms are not all read from the host document: a room of a
///     loaded linked model takes part in the decision and the resolution reports it, so the results table
///     marks the value with «(связь)».
/// </summary>
public sealed class LinkedRoomResolutionTests
{
    private const string LinkedSource = "AR_Основной";

    private static PurposeRoom Room(string? name, string? assignment, string? source = null) => new(
        name,
        new Dictionary<string, string?> { ["Demo_Назначение"] = assignment },
        source);

    private static PurposeContext Context(params PurposeRoom[] rooms) => new(
        new Dictionary<string, string?>(),
        rooms,
        null,
        null,
        false);

    [Test]
    public async Task RoomPairRule_MatchesHostAndLinkedRooms_AndMarksLinked()
    {
        // The owner's office is in the host document, the common area next to it — in the linked model:
        // the pair rule decides the value and reports the linked room.
        var context = Context(Room("Офис", "Собственник (офис)"), Room("МОП", "МОП", LinkedSource));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsPair);
        await Assert.That(resolution.UsedLinkedRooms).IsTrue();
    }

    [Test]
    public async Task RoomPairRule_HostRoomsOnly_DoesNotMarkLinked()
    {
        var context = Context(Room("Офис", "Собственник (офис)"), Room("МОП", "МОП"));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (офис)");
        await Assert.That(resolution.UsedLinkedRooms).IsFalse();
    }

    [Test]
    public async Task RoomsRule_MatchesOneLinkedRoom()
    {
        // A single adjacent room can come from the link too: a door that has no local room at all is
        // resolved by the room of the linked model.
        var context = Context(Room("Служебное", "Служебные помещения", LinkedSource));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Служебные помещения");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
        await Assert.That(resolution.UsedLinkedRooms).IsTrue();
    }

    [Test]
    public async Task RoomsRule_BothRoomsLinked_MarksLinked()
    {
        var context = Context(
            Room("Офис 1", "Собственник (офис)", LinkedSource),
            Room("Офис 2", "Собственник (офис)", LinkedSource));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("Собственник (невозвод.)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.Rooms);
        await Assert.That(resolution.UsedLinkedRooms).IsTrue();
    }

    [Test]
    public async Task RoomNameRule_MatchesLinkedRoomNames()
    {
        // The sanitary rule needs both rooms to be sanitary cabins: both may live in the linked model.
        var context = Context(
            Room("С/У 1", "МОП", LinkedSource),
            Room("С/У 2", "МОП", LinkedSource));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.Value).IsEqualTo("МОП (кабинки с/у)");
        await Assert.That(resolution.MatchedSource).IsEqualTo(RuleSource.RoomsNamed);
        await Assert.That(resolution.UsedLinkedRooms).IsTrue();
    }

    [Test]
    public async Task DefaultValue_DoesNotMarkLinked()
    {
        // A room rule that did not match must not mark the default value as a linked-room result.
        var context = Context(Room("Коридор", "Коридор", LinkedSource));

        var resolution = PurposeResolver.Resolve(PurposeRuleSet.CreateDefault(), context);

        await Assert.That(resolution.MatchedSource).IsNull();
        await Assert.That(resolution.UsedLinkedRooms).IsFalse();
    }

    [Test]
    public async Task ResolveSingleRule_ReportsLinkedRoom()
    {
        // The «Назначение» tab resolves one chosen rule: its linked-room origin is reported there too.
        var context = Context(Room("Служебное", "Служебные помещения", LinkedSource));
        var rule = new PurposeRule(RuleSource.Rooms, "Demo_Назначение", "Служебные помещения", "Служебные помещения");

        var resolution = PurposeResolver.ResolveSingle(PurposeRuleSet.CreateDefault(), rule, context);

        await Assert.That(resolution).IsNotNull();
        await Assert.That(resolution!.UsedLinkedRooms).IsTrue();
    }
}
