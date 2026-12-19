using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Tests;

/// <summary>The write plan: one decision per type, the overwrite mode and the argument checks.</summary>
public sealed class StubCodePlannerTests
{
    private static StubScanResult Scan(params StubCandidate[] candidates) =>
        new(candidates, candidates.Length, 0, 0, 0);

    [Test]
    public async Task EmptyCode_IsWritten_OncePerType()
    {
        var scan = Scan(
            TestCandidates.Create(elementId: 1, typeId: 100),
            TestCandidates.Create(elementId: 2, typeId: 100));

        var plan = StubCodePlanner.Plan(scan, "999", false);

        await Assert.That(plan.Rows.Count).IsEqualTo(2);
        await Assert.That(plan.Rows[0].Action).IsEqualTo(StubPlanAction.Write);
        await Assert.That(plan.Rows[1].Action).IsEqualTo(StubPlanAction.Write);
        await Assert.That(plan.Writes.Count).IsEqualTo(1);
        await Assert.That(plan.Writes[0].TypeId).IsEqualTo(100L);
        await Assert.That(plan.Writes[0].Code).IsEqualTo("999");
        await Assert.That(plan.Types).IsEqualTo(1);
        await Assert.That(plan.WriteTypes).IsEqualTo(1);
        await Assert.That(plan.WriteElements).IsEqualTo(2);
    }

    [Test]
    public async Task SameCodeWithSpaces_IsUnchanged()
    {
        var scan = Scan(TestCandidates.Create(currentCode: " 999 "));

        var plan = StubCodePlanner.Plan(scan, " 999 ", true);

        await Assert.That(plan.Rows[0].Action).IsEqualTo(StubPlanAction.Unchanged);
        await Assert.That(plan.Writes.Count).IsEqualTo(0);
        await Assert.That(plan.UnchangedElements).IsEqualTo(1);
    }

    [Test]
    public async Task StubCode_IsTrimmedBeforeWriting()
    {
        var scan = Scan(TestCandidates.Create());

        var plan = StubCodePlanner.Plan(scan, "  999  ", false);

        await Assert.That(plan.Writes[0].Code).IsEqualTo("999");
    }

    [Test]
    public async Task FilledCode_IsKeptWithoutOverwrite()
    {
        var scan = Scan(TestCandidates.Create(currentCode: "21.02.01"));

        var plan = StubCodePlanner.Plan(scan, "999", false);

        await Assert.That(plan.Rows[0].Action).IsEqualTo(StubPlanAction.KeepExisting);
        await Assert.That(plan.Writes.Count).IsEqualTo(0);
        await Assert.That(plan.KeepExistingElements).IsEqualTo(1);
    }

    [Test]
    public async Task FilledCode_IsOverwrittenWithOverwrite()
    {
        var scan = Scan(TestCandidates.Create(currentCode: "21.02.01"));

        var plan = StubCodePlanner.Plan(scan, "999", true);

        await Assert.That(plan.Rows[0].Action).IsEqualTo(StubPlanAction.Overwrite);
        await Assert.That(plan.Writes.Count).IsEqualTo(1);
        await Assert.That(plan.Writes[0].Action).IsEqualTo(StubPlanAction.Overwrite);
        await Assert.That(plan.Writes[0].CurrentCode).IsEqualTo("21.02.01");
        await Assert.That(plan.OverwriteTypes).IsEqualTo(1);
        await Assert.That(plan.OverwriteElements).IsEqualTo(1);
    }

    [Test]
    public async Task ReadOnlyType_IsKeptEvenWhenEmpty()
    {
        var scan = Scan(TestCandidates.Create(writable: false));

        var plan = StubCodePlanner.Plan(scan, "999", true);

        await Assert.That(plan.Rows[0].Action).IsEqualTo(StubPlanAction.ReadOnly);
        await Assert.That(plan.Writes.Count).IsEqualTo(0);
        await Assert.That(plan.ReadOnlyElements).IsEqualTo(1);
    }

    [Test]
    public async Task TypeDecision_IsMadeOnce_FromTheFirstAppearance()
    {
        // The first element of type 100 carries a code, the second one looks empty: the type was
        // already decided, so the second element must not trigger a contradicting decision.
        var scan = Scan(
            TestCandidates.Create(elementId: 1, typeId: 100, currentCode: "21.02.01"),
            TestCandidates.Create(elementId: 2, typeId: 100),
            TestCandidates.Create(elementId: 3, typeId: 200));

        var plan = StubCodePlanner.Plan(scan, "999", false);

        await Assert.That(plan.Rows[0].Action).IsEqualTo(StubPlanAction.KeepExisting);
        await Assert.That(plan.Rows[1].Action).IsEqualTo(StubPlanAction.KeepExisting);
        await Assert.That(plan.Rows[2].Action).IsEqualTo(StubPlanAction.Write);
        await Assert.That(plan.Writes.Count).IsEqualTo(1);
        await Assert.That(plan.Writes[0].TypeId).IsEqualTo(200L);
    }

    [Test]
    public async Task Writes_FollowTheFirstAppearanceOfTypes()
    {
        var scan = Scan(
            TestCandidates.Create(elementId: 1, typeId: 300),
            TestCandidates.Create(elementId: 2, typeId: 200),
            TestCandidates.Create(elementId: 3, typeId: 300),
            TestCandidates.Create(elementId: 4, typeId: 100));

        var plan = StubCodePlanner.Plan(scan, "999", false);

        await Assert.That(plan.Writes.Select(write => write.TypeId)).IsEquivalentTo(new long[] { 300, 200, 100 });
    }

    [Test]
    public async Task EmptyStubCode_ThrowsArgumentException()
    {
        var scan = Scan(TestCandidates.Create());

        await Assert.That(() => StubCodePlanner.Plan(scan, " ", false)).Throws<ArgumentException>();
        await Assert.That(() => StubCodePlanner.Plan(scan, string.Empty, false)).Throws<ArgumentException>();
    }

    [Test]
    public async Task NullScan_ThrowsArgumentNullException()
    {
        await Assert.That(() => StubCodePlanner.Plan(null!, "999", false)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task EmptyScan_ProducesEmptyPlan()
    {
        var plan = StubCodePlanner.Plan(StubScanResult.Empty, "999", false);

        await Assert.That(plan.Rows.Count).IsEqualTo(0);
        await Assert.That(plan.Writes.Count).IsEqualTo(0);
        await Assert.That(plan.Elements).IsEqualTo(0);
        await Assert.That(plan.Types).IsEqualTo(0);
    }
}
