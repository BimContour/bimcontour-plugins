using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Planning;

namespace BimContour.Revit.LevelParameter.Core.Tests;

public sealed class LevelPlanBuilderTests
{
    [Test]
    public async Task NoStoredSettings_AllLevelsExcludedWithEmptyValue()
    {
        var levels = new[]
        {
            new LevelIdentity("key-1", "Уровень 1"),
            new LevelIdentity("key-2", "Уровень 2")
        };

        var plan = LevelPlanBuilder.Build(levels, null);

        await Assert.That(plan.Count).IsEqualTo(2);
        await Assert.That(plan[0].Key).IsEqualTo("key-1");
        await Assert.That(plan[0].Name).IsEqualTo("Уровень 1");
        await Assert.That(plan[0].IsIncluded).IsFalse();
        await Assert.That(plan[0].Value).IsEqualTo(string.Empty);
        await Assert.That(plan[1].IsIncluded).IsFalse();
    }

    [Test]
    public async Task StoredAssignment_RestoresFlagAndValue()
    {
        var levels = new[]
        {
            new LevelIdentity("key-1", "Уровень 1"),
            new LevelIdentity("key-2", "Уровень 2")
        };
        var stored = new LevelParameterSettings("Этаж", LevelScope.AllInProject, new[]
        {
            new LevelAssignment("key-1", isIncluded: false, value: "Подвал"),
            new LevelAssignment("key-2", isIncluded: true, value: "2")
        }, Array.Empty<long>());

        var plan = LevelPlanBuilder.Build(levels, stored);

        await Assert.That(plan[0].IsIncluded).IsFalse();
        await Assert.That(plan[0].Value).IsEqualTo("Подвал");
        await Assert.That(plan[1].IsIncluded).IsTrue();
        await Assert.That(plan[1].Value).IsEqualTo("2");
    }

    [Test]
    public async Task NewLevel_GetsDefaults_RemovedLevel_IsDropped()
    {
        var levels = new[]
        {
            new LevelIdentity("key-2", "Уровень 2"),
            new LevelIdentity("key-3", "Уровень 3")
        };
        var stored = new LevelParameterSettings("Этаж", LevelScope.ActiveView, new[]
        {
            new LevelAssignment("key-1", isIncluded: true, value: "1"),
            new LevelAssignment("key-2", isIncluded: false, value: "2")
        }, Array.Empty<long>());

        var plan = LevelPlanBuilder.Build(levels, stored);

        await Assert.That(plan.Count).IsEqualTo(2);
        await Assert.That(plan[0].Key).IsEqualTo("key-2");
        await Assert.That(plan[0].IsIncluded).IsFalse();
        await Assert.That(plan[1].Key).IsEqualTo("key-3");
        await Assert.That(plan[1].IsIncluded).IsFalse();
        await Assert.That(plan[1].Value).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Rows_FollowCurrentLevelOrder_NotStoredOrder()
    {
        var levels = new[]
        {
            new LevelIdentity("key-1", "Уровень 1"),
            new LevelIdentity("key-2", "Уровень 2")
        };
        var stored = new LevelParameterSettings("Этаж", LevelScope.AllInProject, new[]
        {
            new LevelAssignment("key-2", isIncluded: true, value: "2"),
            new LevelAssignment("key-1", isIncluded: true, value: "1")
        }, Array.Empty<long>());

        var plan = LevelPlanBuilder.Build(levels, stored);

        await Assert.That(plan[0].Key).IsEqualTo("key-1");
        await Assert.That(plan[1].Key).IsEqualTo("key-2");
    }

    [Test]
    public async Task DuplicateStoredKey_FirstAssignmentWins()
    {
        var levels = new[] { new LevelIdentity("key-1", "Уровень 1") };
        var stored = new LevelParameterSettings("Этаж", LevelScope.AllInProject, new[]
        {
            new LevelAssignment("key-1", isIncluded: true, value: "первое"),
            new LevelAssignment("key-1", isIncluded: false, value: "второе")
        }, Array.Empty<long>());

        var plan = LevelPlanBuilder.Build(levels, stored);

        await Assert.That(plan[0].IsIncluded).IsTrue();
        await Assert.That(plan[0].Value).IsEqualTo("первое");
    }
}
