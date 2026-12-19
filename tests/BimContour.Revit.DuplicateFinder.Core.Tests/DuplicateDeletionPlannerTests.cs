using BimContour.Revit.DuplicateFinder.Core.Deletion;
using BimContour.Revit.DuplicateFinder.Core.Detection;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

public sealed class DuplicateDeletionPlannerTests
{
    private static DuplicateReport Report(params DuplicateCluster[] clusters) =>
        new(clusters, 10, 0);

    [Test]
    public async Task PairWithBothRowsSelected_DeletesOnlyTheDuplicate()
    {
        var report = Report(TestData.Cluster(1, 10, 20));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { 10L, 20L });

        await Assert.That(plan.DeleteIds.Count).IsEqualTo(1);
        await Assert.That(plan.DeleteIds[0]).IsEqualTo(20L);
        await Assert.That(plan.SkippedPrimaryCount).IsEqualTo(1);
        await Assert.That(plan.HasActions).IsTrue();
    }

    [Test]
    public async Task PairWithOnlyDuplicateSelected_DeletesTheDuplicate()
    {
        var report = Report(TestData.Cluster(1, 10, 20));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { 20L });

        await Assert.That(plan.DeleteIds.Count).IsEqualTo(1);
        await Assert.That(plan.DeleteIds[0]).IsEqualTo(20L);
        await Assert.That(plan.SkippedPrimaryCount).IsEqualTo(0);
    }

    [Test]
    public async Task PairWithOnlyPrimarySelected_DeletesItAndLeavesTheOtherElement()
    {
        var report = Report(TestData.Cluster(1, 10, 20));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { 10L });

        await Assert.That(plan.DeleteIds.Count).IsEqualTo(1);
        await Assert.That(plan.DeleteIds[0]).IsEqualTo(10L);
    }

    [Test]
    public async Task GroupWithAllRowsSelected_DeletesDuplicatesAndKeepsPrimary()
    {
        var report = Report(TestData.Cluster(1, 10, 20, 30));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { 10L, 20L, 30L });

        await Assert.That(string.Join(",", plan.DeleteIds)).IsEqualTo("20,30");
        await Assert.That(plan.SkippedPrimaryCount).IsEqualTo(1);
    }

    [Test]
    public async Task SelectedDuplicatesFromDifferentPairs_DeleteOneFromEachPair()
    {
        var report = Report(
            TestData.Cluster(1, 10, 20),
            TestData.Cluster(2, 100, 200));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { 20L, 200L });

        await Assert.That(string.Join(",", plan.DeleteIds)).IsEqualTo("20,200");
        await Assert.That(plan.SkippedPrimaryCount).IsEqualTo(0);
    }

    [Test]
    public async Task DuplicateSelection_IsDeduplicated()
    {
        var report = Report(TestData.Cluster(1, 10, 20));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { 20L, 20L });

        await Assert.That(plan.DeleteIds.Count).IsEqualTo(1);
        await Assert.That(plan.DeleteIds[0]).IsEqualTo(20L);
    }

    [Test]
    public async Task NegativeDuplicateId_IsSkippedAsUnreadable()
    {
        var report = Report(TestData.Cluster(1, 10, -5));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { -5L });

        await Assert.That(plan.HasActions).IsFalse();
        await Assert.That(plan.SkippedUnreadableCount).IsEqualTo(1);
    }

    [Test]
    public async Task UnknownSelectedId_IsSkipped()
    {
        var report = Report(TestData.Cluster(1, 10, 20));

        var plan = DuplicateDeletionPlanner.Plan(report, new[] { 999L, 20L });

        await Assert.That(plan.DeleteIds.Count).IsEqualTo(1);
        await Assert.That(plan.DeleteIds[0]).IsEqualTo(20L);
        await Assert.That(plan.SkippedUnknownCount).IsEqualTo(1);
    }

    [Test]
    public async Task RemoveDeleted_DropsAResolvedPair()
    {
        var report = Report(TestData.Cluster(1, 10, 20), TestData.Cluster(2, 30, 40));

        var remaining = DuplicateDeletionPlanner.RemoveDeleted(report, new[] { 20L });

        await Assert.That(remaining.ClusterCount).IsEqualTo(1);
        await Assert.That(remaining.Clusters[0].Number).IsEqualTo(1);
        await Assert.That(remaining.Clusters[0].Primary.ElementId).IsEqualTo(30L);
        await Assert.That(remaining.DuplicateCount).IsEqualTo(1);
    }

    [Test]
    public async Task RemoveDeleted_KeepsTheGroupWithThreeMembers()
    {
        var report = Report(TestData.Cluster(1, 10, 20, 30));

        var remaining = DuplicateDeletionPlanner.RemoveDeleted(report, new[] { 20L });

        await Assert.That(remaining.ClusterCount).IsEqualTo(1);
        await Assert.That(remaining.Clusters[0].Members.Count).IsEqualTo(2);
        await Assert.That(remaining.Clusters[0].Primary.ElementId).IsEqualTo(10L);
        await Assert.That(remaining.DuplicateCount).IsEqualTo(1);
    }

    [Test]
    public async Task RemoveDeleted_WhenPrimaryWasDeleted_PromotesTheFirstSurvivor()
    {
        var report = Report(TestData.Cluster(1, 10, 20, 30));

        var remaining = DuplicateDeletionPlanner.RemoveDeleted(report, new[] { 10L });

        await Assert.That(remaining.ClusterCount).IsEqualTo(1);
        await Assert.That(remaining.Clusters[0].Primary.ElementId).IsEqualTo(20L);
        await Assert.That(remaining.Clusters[0].Members[0].IsPrimary).IsTrue();
        await Assert.That(remaining.Clusters[0].Members[1].IsPrimary).IsFalse();
    }

    [Test]
    public async Task RemoveDeleted_WithNoAffectedMembers_ReturnsTheSameReport()
    {
        var report = Report(TestData.Cluster(1, 10, 20));

        var remaining = DuplicateDeletionPlanner.RemoveDeleted(report, new[] { 999L });

        await Assert.That(ReferenceEquals(remaining, report)).IsTrue();
    }
}
