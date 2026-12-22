using BimContour.Revit.CurtainWallRounding.Core.Planning;
using BimContour.Revit.CurtainWallRounding.Core.Rounding;

namespace BimContour.Revit.CurtainWallRounding.Core.Tests;

/// <summary>The rounding plan: one decision per sampled curtain wall, in source order.</summary>
public sealed class RoundingPlannerTests
{
    private static CurtainWallLengthSample Sample(
        long elementId = 1,
        double length = 528.94486,
        bool isStraight = true) =>
        new(elementId, "Витраж", "Этаж 1", length, isStraight);

    [Test]
    public async Task Plan_SeparatesRoundedUnchangedAndSkippedWalls()
    {
        var plan = RoundingPlanner.Plan(
        [
            Sample(1, 528.94486),
            Sample(2, 895d),
            Sample(3, 751.03757, isStraight: false),
            Sample(4, double.NaN),
            Sample(5, 0.4)
        ], RoundingDirection.Nearest);

        await Assert.That(plan.Total).IsEqualTo(5);
        await Assert.That(plan.ToRound).IsEqualTo(1);
        await Assert.That(plan.Unchanged).IsEqualTo(1);
        await Assert.That(plan.Skipped).IsEqualTo(3);
        await Assert.That(plan.Direction).IsEqualTo(RoundingDirection.Nearest);

        await Assert.That(plan.Rows[0].Action).IsEqualTo(RoundingAction.Round);
        await Assert.That(plan.Rows[0].OriginalLengthMillimeters).IsEqualTo(528.94486);
        await Assert.That(plan.Rows[0].TargetLengthMillimeters).IsEqualTo(530d);
        await Assert.That(plan.Rows[0].DeltaMillimeters).IsEqualTo(530d - 528.94486);
        await Assert.That(plan.Rows[0].SkipReason).IsEqualTo(RoundingSkipReason.None);

        await Assert.That(plan.Rows[1].Action).IsEqualTo(RoundingAction.Unchanged);
        await Assert.That(plan.Rows[1].TargetLengthMillimeters).IsEqualTo(895d);

        await Assert.That(plan.Rows[2].Action).IsEqualTo(RoundingAction.Skip);
        await Assert.That(plan.Rows[2].SkipReason).IsEqualTo(RoundingSkipReason.NotStraight);
        await Assert.That(plan.Rows[2].TargetLengthMillimeters).IsEqualTo(751.03757);
        await Assert.That(plan.Rows[2].DeltaMillimeters).IsEqualTo(0d);

        await Assert.That(plan.Rows[3].SkipReason).IsEqualTo(RoundingSkipReason.InvalidLength);
        await Assert.That(plan.Rows[4].SkipReason).IsEqualTo(RoundingSkipReason.NonPositiveTarget);
    }

    [Test]
    [Arguments(RoundingDirection.Up, 530d)]
    [Arguments(RoundingDirection.Down, 525d)]
    [Arguments(RoundingDirection.Nearest, 530d)]
    public async Task Plan_UsesTheSelectedDirection(RoundingDirection direction, double expectedTarget)
    {
        var plan = RoundingPlanner.Plan([Sample(10, 528.94486)], direction);

        await Assert.That(plan.Rows[0].TargetLengthMillimeters).IsEqualTo(expectedTarget);
        await Assert.That(plan.Direction).IsEqualTo(direction);
    }

    [Test]
    public async Task Plan_PreservesOrderAndIdentity()
    {
        var plan = RoundingPlanner.Plan(
        [
            new CurtainWallLengthSample(50, "Тип Б", "Уровень 2", 1001d),
            new CurtainWallLengthSample(10, null, null, 1002d)
        ], RoundingDirection.Up);

        await Assert.That(plan.Rows[0].ElementId).IsEqualTo(50L);
        await Assert.That(plan.Rows[0].TypeName).IsEqualTo("Тип Б");
        await Assert.That(plan.Rows[0].LevelName).IsEqualTo("Уровень 2");
        await Assert.That(plan.Rows[0].TargetLengthMillimeters).IsEqualTo(1005d);
        await Assert.That(plan.Rows[1].ElementId).IsEqualTo(10L);
        await Assert.That(plan.Rows[1].TypeName).IsEqualTo(string.Empty);
        await Assert.That(plan.Rows[1].LevelName).IsEqualTo(string.Empty);
        await Assert.That(plan.Rows[1].TargetLengthMillimeters).IsEqualTo(1005d);
    }

    [Test]
    public async Task Plan_EmptySamples_ReturnsEmptyPlan()
    {
        var plan = RoundingPlanner.Plan([], RoundingDirection.Nearest);

        await Assert.That(plan.Total).IsEqualTo(0);
        await Assert.That(plan.ToRound).IsEqualTo(0);
        await Assert.That(plan.Rows.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Plan_NullSamples_Throws()
    {
        await Assert.That(() => RoundingPlanner.Plan(null!, RoundingDirection.Nearest))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Plan_UnknownDirection_Throws()
    {
        await Assert.That(() => RoundingPlanner.Plan([Sample()], (RoundingDirection)99))
            .Throws<ArgumentOutOfRangeException>();
    }
}
