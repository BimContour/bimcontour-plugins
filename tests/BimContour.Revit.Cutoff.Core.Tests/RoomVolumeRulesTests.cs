using BimContour.Revit.Cutoff.Core.Planning;

namespace BimContour.Revit.Cutoff.Core.Tests;

/// <summary>
///     Проверки маркера 3D-объёма помещения: формат комментария, распознавание RoomId (в том числе
///     без ложного совпадения «RoomId=12» ↔ «RoomId=123») и перевод единиц.
/// </summary>
public sealed class RoomVolumeRulesTests
{
    [Test]
    public async Task BuildComment_MatchesSourceMarker()
    {
        var comment = RoomVolumeRules.BuildComment("101", 42);

        await Assert.That(comment).IsEqualTo("Объем помещения 101; RoomId=42");
    }

    [Test]
    public async Task TryParseRoomId_ReadsIdFromMarker()
    {
        var parsed = RoomVolumeRules.TryParseRoomId("Объем помещения 101; RoomId=42", out var roomId);

        await Assert.That(parsed).IsTrue();
        await Assert.That(roomId).IsEqualTo(42L);
    }

    [Test]
    public async Task TryParseRoomId_ForeignComment_False()
    {
        await Assert.That(RoomVolumeRules.TryParseRoomId("ТЭП: объём этажа (можно удалить)", out _)).IsFalse();
        await Assert.That(RoomVolumeRules.TryParseRoomId(null, out _)).IsFalse();
        await Assert.That(RoomVolumeRules.TryParseRoomId("RoomId=", out _)).IsFalse();
    }

    [Test]
    public async Task TryParseRoomId_PrefixDoesNotMatchLongerId()
    {
        // Source used Contains("RoomId=12") and falsely matched "RoomId=123"; the token parser
        // consumes the whole digit run, so only the exact room id matches.
        var parsed = RoomVolumeRules.TryParseRoomId("Объем помещения 101; RoomId=123", out var roomId);

        await Assert.That(parsed).IsTrue();
        await Assert.That(roomId).IsEqualTo(123L);
        await Assert.That(RoomVolumeRules.ContainsRoomId("RoomId=123", 12)).IsFalse();
        await Assert.That(RoomVolumeRules.ContainsRoomId("RoomId=123", 123)).IsTrue();
    }

    [Test]
    public async Task ToCubicMeters_ConvertsCubicFeet()
    {
        await Assert.That(RoomVolumeRules.ToCubicMeters(1.0)).IsEqualTo(0.028316846592);
        await Assert.That(RoomVolumeRules.ToSquareMeters(1.0)).IsEqualTo(0.09290304);
    }

    [Test]
    public async Task IsOwnApplicationId_RecognizesCurrentVolumes()
    {
        await Assert.That(RoomVolumeRules.IsOwnApplicationId("BimContour.Revit.Cutoff.RoomVolume")).IsTrue();
        await Assert.That(RoomVolumeRules.IsOwnApplicationId("Some.Other.Volume")).IsFalse();
        await Assert.That(RoomVolumeRules.IsOwnApplicationId(string.Empty)).IsFalse();
        await Assert.That(RoomVolumeRules.IsOwnApplicationId(null)).IsFalse();
    }
}
