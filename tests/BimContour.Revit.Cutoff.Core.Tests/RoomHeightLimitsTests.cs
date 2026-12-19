using BimContour.Revit.Cutoff.Core.Planning;

namespace BimContour.Revit.Cutoff.Core.Tests;

/// <summary>
///     Проверки порогов высот помещений: граница «надземности» (фильтр «только надземные» по
///     умолчанию выключен, как в источнике, но при включении подземные помещения пропускаются).
/// </summary>
public sealed class RoomHeightLimitsTests
{
    private const double FeetPerMillimetre = 1.0 / 304.8;

    [Test]
    public async Task IsAboveGround_BelowThreshold_False()
    {
        var below = (-10.1 * FeetPerMillimetre);

        await Assert.That(RoomHeightLimits.IsAboveGround(below)).IsFalse();
    }

    [Test]
    public async Task IsAboveGround_AtThreshold_True()
    {
        // The source accepted a room whose bottom is exactly at −10 mm.
        var atThreshold = -10.0 * FeetPerMillimetre;

        await Assert.That(RoomHeightLimits.IsAboveGround(atThreshold)).IsTrue();
    }

    [Test]
    public async Task IsAboveGround_AboveGround_True()
    {
        await Assert.That(RoomHeightLimits.IsAboveGround(0)).IsTrue();
    }

    [Test]
    public async Task IsAboveGround_UnknownBox_False()
    {
        // A room without a readable bounding box is skipped by the above-ground filter as well.
        await Assert.That(RoomHeightLimits.IsAboveGround(null)).IsFalse();
    }
}
