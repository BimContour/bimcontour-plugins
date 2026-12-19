using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Tests;

/// <summary>The run summary: the scan counters, the status counters and the distinct type counters.</summary>
public sealed class StubCodeRunSummaryTests
{
    private static StubScanResult Scan() =>
        new(Array.Empty<StubCandidate>(), elementsScanned: 12, elementsWithoutType: 1, elementsWithoutParameter: 2, elementsUnreadable: 3);

    private static StubPlanRow Row(long elementId, long typeId, StubPlanAction action) =>
        new(TestCandidates.Create(elementId: elementId, typeId: typeId), action);

    [Test]
    public async Task Counters_AreCountedPerStatusAndPerDistinctType()
    {
        var planRows = new[]
        {
            Row(1, 100, StubPlanAction.Write),
            Row(2, 100, StubPlanAction.Write),
            Row(3, 200, StubPlanAction.Overwrite),
            Row(4, 300, StubPlanAction.Unchanged),
            Row(5, 300, StubPlanAction.Unchanged),
            Row(6, 400, StubPlanAction.KeepExisting),
            Row(7, 500, StubPlanAction.ReadOnly)
        };
        var writes = new[]
        {
            new StubCodeTypeWrite(100, null, StubPlanAction.Write, "999"),
            new StubCodeTypeWrite(200, "42", StubPlanAction.Overwrite, "999")
        };
        var plan = new StubCodePlan(Scan(), planRows, writes);

        var resultRows = new[]
        {
            new StubResultRow(planRows[0], StubResultStatus.Written, null),
            new StubResultRow(planRows[1], StubResultStatus.Written, null),
            new StubResultRow(planRows[2], StubResultStatus.Overwritten, "Код был «42»."),
            new StubResultRow(planRows[3], StubResultStatus.Unchanged, null),
            new StubResultRow(planRows[4], StubResultStatus.Unchanged, null),
            new StubResultRow(planRows[5], StubResultStatus.KeepExisting, "Код уже заполнен: «7»."),
            new StubResultRow(planRows[6], StubResultStatus.Failed, "Не удалось записать параметр типа.")
        };

        var summary = StubRunSummary.From(plan, resultRows);

        await Assert.That(summary.ElementsScanned).IsEqualTo(12);
        await Assert.That(summary.ElementsWithoutType).IsEqualTo(1);
        await Assert.That(summary.ElementsWithoutParameter).IsEqualTo(2);
        await Assert.That(summary.ElementsUnreadable).IsEqualTo(3);
        await Assert.That(summary.Elements).IsEqualTo(7);
        await Assert.That(summary.Types).IsEqualTo(5);
        await Assert.That(summary.WrittenTypes).IsEqualTo(1);
        await Assert.That(summary.OverwrittenTypes).IsEqualTo(1);
        await Assert.That(summary.FailedTypes).IsEqualTo(1);
        await Assert.That(summary.WrittenElements).IsEqualTo(2);
        await Assert.That(summary.OverwrittenElements).IsEqualTo(1);
        await Assert.That(summary.UnchangedElements).IsEqualTo(2);
        await Assert.That(summary.KeepExistingElements).IsEqualTo(1);
        await Assert.That(summary.ReadOnlyElements).IsEqualTo(0);
        await Assert.That(summary.MissingParameterElements).IsEqualTo(0);
        await Assert.That(summary.FailedElements).IsEqualTo(1);
        await Assert.That(summary.HasProblems).IsTrue();
    }

    [Test]
    public async Task CleanRun_HasNoProblems()
    {
        var planRows = new[]
        {
            Row(1, 100, StubPlanAction.Write),
            Row(2, 200, StubPlanAction.Overwrite),
            Row(3, 300, StubPlanAction.Unchanged),
            Row(4, 400, StubPlanAction.KeepExisting)
        };
        var plan = new StubCodePlan(Scan(), planRows, Array.Empty<StubCodeTypeWrite>());
        var resultRows = new[]
        {
            new StubResultRow(planRows[0], StubResultStatus.Written, null),
            new StubResultRow(planRows[1], StubResultStatus.Overwritten, null),
            new StubResultRow(planRows[2], StubResultStatus.Unchanged, null),
            new StubResultRow(planRows[3], StubResultStatus.KeepExisting, null)
        };

        var summary = StubRunSummary.From(plan, resultRows);

        await Assert.That(summary.HasProblems).IsFalse();
    }

    [Test]
    public async Task EveryProblemStatus_SetsHasProblems()
    {
        var planRows = new[]
        {
            Row(1, 100, StubPlanAction.ReadOnly),
            Row(2, 200, StubPlanAction.Write),
            Row(3, 300, StubPlanAction.Write)
        };
        var plan = new StubCodePlan(Scan(), planRows, Array.Empty<StubCodeTypeWrite>());
        var resultRows = new[]
        {
            new StubResultRow(planRows[0], StubResultStatus.ReadOnly, null),
            new StubResultRow(planRows[1], StubResultStatus.MissingParameter, null),
            new StubResultRow(planRows[2], StubResultStatus.Failed, null)
        };

        var summary = StubRunSummary.From(plan, resultRows);

        await Assert.That(summary.HasProblems).IsTrue();
        await Assert.That(summary.ReadOnlyElements).IsEqualTo(1);
        await Assert.That(summary.MissingParameterElements).IsEqualTo(1);
        await Assert.That(summary.FailedElements).IsEqualTo(1);
        await Assert.That(summary.FailedTypes).IsEqualTo(1);
    }

    [Test]
    public async Task NullArguments_ThrowArgumentNullException()
    {
        await Assert.That(() => StubRunSummary.From(null!, Array.Empty<StubResultRow>())).Throws<ArgumentNullException>();
        await Assert.That(() => StubRunSummary.From(StubCodePlanner.Plan(StubScanResult.Empty, "999", false), null!))
            .Throws<ArgumentNullException>();
    }
}
