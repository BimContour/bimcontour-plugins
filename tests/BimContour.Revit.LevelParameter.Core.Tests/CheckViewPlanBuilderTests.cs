using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;

namespace BimContour.Revit.LevelParameter.Core.Tests;

public sealed class CheckViewPlanBuilderTests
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

        var plan = CheckViewPlanBuilder.Build(levels);

        await Assert.That(plan.Count).IsEqualTo(2);
        await Assert.That(plan[0].Key).IsEqualTo("key-2");
        await Assert.That(plan[1].Key).IsEqualTo("key-3");
    }

    [Test]
    public async Task ViewName_IsExactString()
    {
        await Assert.That(CheckViewPlanBuilder.ViewNameFor("Этаж 1")).IsEqualTo("3D — Этаж 1");
    }

    [Test]
    public async Task TemplateName_IsViewNameWithSuffix()
    {
        await Assert.That(CheckViewPlanBuilder.TemplateNameFor("Этаж 1")).IsEqualTo("3D — Этаж 1 — шаблон");
    }

    [Test]
    public async Task Rows_CarryTemplateNames()
    {
        var levels = new[]
        {
            new LevelPlanRow("key-1", "Подвал", isIncluded: true, value: "П"),
            new LevelPlanRow("key-2", "Этаж 1", isIncluded: true, value: "1")
        };

        var plan = CheckViewPlanBuilder.Build(levels);

        await Assert.That(plan[0].TemplateName).IsEqualTo("3D — Подвал — шаблон");
        await Assert.That(plan[1].TemplateName).IsEqualTo("3D — Этаж 1 — шаблон");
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

        var plan = CheckViewPlanBuilder.Build(levels);

        await Assert.That(plan[0].ViewName).IsEqualTo("3D — Подвал");
        await Assert.That(plan[1].ViewName).IsEqualTo("3D — Этаж 1");
        await Assert.That(plan[2].ViewName).IsEqualTo("3D — Кровля");
    }

    [Test]
    public async Task FilterValue_IsTransferred()
    {
        var levels = new[] { new LevelPlanRow("key-1", "Этаж 1", isIncluded: true, value: "2") };

        var plan = CheckViewPlanBuilder.Build(levels);

        await Assert.That(plan[0].FilterValue).IsEqualTo("2");
        await Assert.That(plan[0].LevelName).IsEqualTo("Этаж 1");
    }

    [Test]
    public async Task AllLevelsExcluded_EmptyPlan()
    {
        var levels = new[]
        {
            new LevelPlanRow("key-1", "Этаж 1", isIncluded: false, value: "1"),
            new LevelPlanRow("key-2", "Этаж 2", isIncluded: false, value: "2")
        };

        var plan = CheckViewPlanBuilder.Build(levels);

        await Assert.That(plan.Count).IsEqualTo(0);
    }

    [Test]
    public async Task NullLevels_Throws()
    {
        await Assert.That(() => CheckViewPlanBuilder.Build(null!)).Throws<ArgumentNullException>();
    }
}
