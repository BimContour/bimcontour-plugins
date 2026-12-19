using BimContour.Revit.Cutoff.Core.Planning;

namespace BimContour.Revit.Cutoff.Core.Tests;

/// <summary>
///     Проверки чистых правил высот: подбор верхнего уровня, диагностика попаданий, сверка
///     «уже верно» и правило опускания выбросов вверх.
/// </summary>
public sealed class RoomHeightPolicyTests
{
    private const double Tolerance = 10.0 / 304.8;

    [Test]
    public async Task ChooseUpperLevelIndex_NoLevels_ReturnsMinusOne()
    {
        await Assert.That(RoomTopRules.ChooseUpperLevelIndex(Array.Empty<double>(), 3.0, Tolerance)).IsEqualTo(-1);
    }

    [Test]
    public async Task ChooseUpperLevelIndex_FirstLevelNotBelowTarget()
    {
        // Levels are 0, 3, 6 ft; the target 3.02 ft matches the 3 ft level (within tolerance),
        // not the 6 ft one: the first level not below the target wins.
        var index = RoomTopRules.ChooseUpperLevelIndex(new[] { 6.0, 0.0, 3.0 }, 3.02, Tolerance);

        await Assert.That(index).IsEqualTo(2);
    }

    [Test]
    public async Task ChooseUpperLevelIndex_TargetAboveAllLevels_ReturnsClosest()
    {
        var index = RoomTopRules.ChooseUpperLevelIndex(new[] { 0.0, 3.0, 6.0 }, 8.0, Tolerance);

        await Assert.That(index).IsEqualTo(2);
    }

    [Test]
    public async Task BuildHitGroups_GroupsValuesAndSortsByCount()
    {
        var groups = RoomTopRules.BuildHitGroups(new[] { 3.0, 3.001, 12.0 });

        // 3.0 ft and 3.001 ft fall into the same 10 mm bin (914.6 mm), 12 ft is a separate group;
        // the bigger group goes first.
        await Assert.That(groups.StartsWith("914", StringComparison.Ordinal)).IsTrue();
        await Assert.That(groups).Contains("mm:2");
        await Assert.That(groups).Contains("mm:1");
    }

    [Test]
    public async Task BuildHitGroups_NoValues_ReturnsEmpty()
    {
        await Assert.That(RoomTopRules.BuildHitGroups(Array.Empty<double>())).IsEmpty();
    }

    [Test]
    public async Task IsAlreadyCorrect_TopAndLevelMatch_True()
    {
        await Assert.That(RoomTopRules.IsAlreadyCorrect(3.0, 3.001, Tolerance, 42, 42)).IsTrue();
    }

    [Test]
    public async Task IsAlreadyCorrect_OtherLevel_False()
    {
        // The mark may coincide while the upper level differs: the offset compensates it, but the
        // algorithm rewrites such a room, so it is not "already correct".
        await Assert.That(RoomTopRules.IsAlreadyCorrect(3.0, 3.0, Tolerance, 42, 43)).IsFalse();
    }

    [Test]
    public async Task IsAlreadyCorrect_TopOutsideTolerance_False()
    {
        await Assert.That(RoomTopRules.IsAlreadyCorrect(3.0, 3.5, Tolerance, 42, 42)).IsFalse();
    }

    [Test]
    public async Task ShouldAdjustUpward_AbovePrevailingPlusTolerance_True()
    {
        await Assert.That(RoomTopRules.ShouldAdjustUpward(12.0, 3.0, Tolerance)).IsTrue();
    }

    [Test]
    public async Task ShouldAdjustUpward_AtPrevailingOrBelow_False()
    {
        await Assert.That(RoomTopRules.ShouldAdjustUpward(3.0, 3.0, Tolerance)).IsFalse();
        await Assert.That(RoomTopRules.ShouldAdjustUpward(2.5, 3.0, Tolerance)).IsFalse();
    }
}
