using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;

namespace BimContour.Revit.LevelParameter.Core.Tests;

public sealed class LevelViewPlanBuilderTests
{
    [Test]
    public async Task OnlyIncludedLevels_BecomeRows()
    {
        var levels = new[]
        {
            new LevelPlanRow("key-1", "Этаж 1", isIncluded: false, value: "1"),
            new LevelPlanRow("key-2", "Этаж 2", isIncluded: true, value: "2"),
            new LevelPlanRow("key-3", "Этаж 3", isIncluded: true, value: "3")
        };

        var plan = LevelViewPlanBuilder.Build(levels, LevelViewKind.FloorPlan);

        await Assert.That(plan.Count).IsEqualTo(2);
        await Assert.That(plan[0].Key).IsEqualTo("key-2");
        await Assert.That(plan[1].Key).IsEqualTo("key-3");
    }

    [Test]
    public async Task FloorPlanName_IsExactString()
    {
        await Assert.That(LevelViewPlanBuilder.ViewNameFor(LevelViewKind.FloorPlan, "Этаж 1")).IsEqualTo("План Этаж 1");
    }

    [Test]
    public async Task ThreeDName_IsExactString()
    {
        await Assert.That(LevelViewPlanBuilder.ViewNameFor(LevelViewKind.ThreeD, "Этаж 1")).IsEqualTo("3D Этаж 1");
    }

    [Test]
    public async Task TemplateCopyName_IsViewNameWithSuffix()
    {
        await Assert.That(LevelViewPlanBuilder.TemplateCopyNameFor("План Этаж 1")).IsEqualTo("План Этаж 1 — шаблон");
    }

    [Test]
    public async Task ViewName_ProhibitedCharacters_AreReplaced()
    {
        // A level named «Этаж: 1» must not make the view name invalid for Revit.
        await Assert.That(LevelViewPlanBuilder.ViewNameFor(LevelViewKind.FloorPlan, "Этаж: 1")).IsEqualTo("План Этаж 1");
    }

    [Test]
    public async Task Rows_FollowLevelOrder()
    {
        var levels = new[]
        {
            new LevelPlanRow("key-1", "Подвал", isIncluded: true, value: "П"),
            new LevelPlanRow("key-2", "Этаж 1", isIncluded: true, value: "1"),
            new LevelPlanRow("key-3", "Кровля", isIncluded: true, value: "К")
        };

        var plan = LevelViewPlanBuilder.Build(levels, LevelViewKind.ThreeD);

        await Assert.That(plan[0].ViewName).IsEqualTo("3D Подвал");
        await Assert.That(plan[1].ViewName).IsEqualTo("3D Этаж 1");
        await Assert.That(plan[2].ViewName).IsEqualTo("3D Кровля");
    }

    [Test]
    public async Task FilterValueAndLevelName_AreTransferred()
    {
        var levels = new[] { new LevelPlanRow("key-1", "Этаж 1", isIncluded: true, value: "2") };

        var plan = LevelViewPlanBuilder.Build(levels, LevelViewKind.FloorPlan);

        await Assert.That(plan[0].FilterValue).IsEqualTo("2");
        await Assert.That(plan[0].LevelName).IsEqualTo("Этаж 1");
        await Assert.That(plan[0].ViewName).IsEqualTo("План Этаж 1");
    }

    [Test]
    public async Task AllLevelsExcluded_EmptyPlan()
    {
        var levels = new[]
        {
            new LevelPlanRow("key-1", "Этаж 1", isIncluded: false, value: "1"),
            new LevelPlanRow("key-2", "Этаж 2", isIncluded: false, value: "2")
        };

        var plan = LevelViewPlanBuilder.Build(levels, LevelViewKind.ThreeD);

        await Assert.That(plan.Count).IsEqualTo(0);
    }

    [Test]
    public async Task NullLevels_Throws()
    {
        await Assert.That(() => LevelViewPlanBuilder.Build(null!, LevelViewKind.FloorPlan)).Throws<ArgumentNullException>();
    }
}
