using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Tests;

/// <summary>The result builder: the write outcome of a type mapped to the status of every element of it.</summary>
public sealed class StubCodeResultBuilderTests
{
    private static StubCodePlan PlanWith(params StubPlanRow[] rows) =>
        new(StubScanResult.Empty, rows, Array.Empty<StubCodeTypeWrite>());

    private static StubPlanRow Row(StubCandidate candidate, StubPlanAction action) => new(candidate, action);

    [Test]
    public async Task WrittenAndOverwrittenOutcomes_MapToResultStatuses()
    {
        var plan = PlanWith(
            Row(TestCandidates.Create(elementId: 1, typeId: 100), StubPlanAction.Write),
            Row(TestCandidates.Create(elementId: 2, typeId: 200, currentCode: "42"), StubPlanAction.Overwrite));

        var outcomes = new Dictionary<long, StubWriteOutcome>
        {
            [100] = StubWriteOutcome.Written,
            [200] = StubWriteOutcome.Overwritten
        };

        var result = StubCodeResultBuilder.Build(plan, outcomes);

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.Written);
        await Assert.That(result.Rows[0].Message).IsNull();
        await Assert.That(result.Rows[0].ElementId).IsEqualTo(1L);
        await Assert.That(result.Rows[0].Reason).IsEqualTo(EmptyElementReason.NotVisibleIn3D);
        await Assert.That(result.Rows[1].Status).IsEqualTo(StubResultStatus.Overwritten);
        await Assert.That(result.Rows[1].Message).IsEqualTo("Код был «42».");
    }

    [Test]
    public async Task ElementsOfOneType_ShareTheTypeOutcome()
    {
        var plan = PlanWith(
            Row(TestCandidates.Create(elementId: 1, typeId: 100), StubPlanAction.Write),
            Row(TestCandidates.Create(elementId: 2, typeId: 100), StubPlanAction.Write));

        var result = StubCodeResultBuilder.Build(
            plan,
            new Dictionary<long, StubWriteOutcome> { [100] = StubWriteOutcome.Written });

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.Written);
        await Assert.That(result.Rows[1].Status).IsEqualTo(StubResultStatus.Written);
    }

    [Test]
    public async Task FailedOutcome_IsFailed()
    {
        var plan = PlanWith(Row(TestCandidates.Create(typeId: 100), StubPlanAction.Write));

        var result = StubCodeResultBuilder.Build(
            plan,
            new Dictionary<long, StubWriteOutcome> { [100] = StubWriteOutcome.Failed });

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.Failed);
        await Assert.That(result.Rows[0].Message).IsEqualTo("Не удалось записать параметр типа.");
    }

    [Test]
    public async Task ReadOnlyOutcome_IsReadOnly()
    {
        var plan = PlanWith(Row(TestCandidates.Create(typeId: 100), StubPlanAction.Write));

        var result = StubCodeResultBuilder.Build(
            plan,
            new Dictionary<long, StubWriteOutcome> { [100] = StubWriteOutcome.ReadOnly });

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.ReadOnly);
        await Assert.That(result.Rows[0].Message).IsEqualTo("Параметр типа доступен только для чтения.");
    }

    [Test]
    public async Task MissingParameterOutcome_IsMissingParameter()
    {
        var plan = PlanWith(Row(TestCandidates.Create(typeId: 100), StubPlanAction.Write));

        var result = StubCodeResultBuilder.Build(
            plan,
            new Dictionary<long, StubWriteOutcome> { [100] = StubWriteOutcome.MissingParameter });

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.MissingParameter);
        await Assert.That(result.Rows[0].Message).IsEqualTo("У типа нет параметра кода.");
    }

    [Test]
    public async Task MissingOutcome_IsFailedWithMissingTypeMessage()
    {
        var plan = PlanWith(Row(TestCandidates.Create(typeId: 100), StubPlanAction.Write));

        var result = StubCodeResultBuilder.Build(plan, new Dictionary<long, StubWriteOutcome>());

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.Failed);
        await Assert.That(result.Rows[0].Message).IsEqualTo("Тип не записан.");
    }

    [Test]
    public async Task OverwrittenOutcomeWithoutCurrentCode_SaysTheCodeWasEmpty()
    {
        var plan = PlanWith(Row(TestCandidates.Create(typeId: 100), StubPlanAction.Overwrite));

        var result = StubCodeResultBuilder.Build(
            plan,
            new Dictionary<long, StubWriteOutcome> { [100] = StubWriteOutcome.Overwritten });

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.Overwritten);
        await Assert.That(result.Rows[0].Message).IsEqualTo("Код был пуст.");
    }

    [Test]
    public async Task MismatchedOutcome_IsFailed()
    {
        // The type was planned as an overwrite but reported a plain write: the result is not trusted.
        var plan = PlanWith(Row(TestCandidates.Create(typeId: 100, currentCode: "42"), StubPlanAction.Overwrite));

        var result = StubCodeResultBuilder.Build(
            plan,
            new Dictionary<long, StubWriteOutcome> { [100] = StubWriteOutcome.Written });

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.Failed);
    }

    [Test]
    public async Task PlanOnlyActions_MapWithoutOutcomes()
    {
        var plan = PlanWith(
            Row(TestCandidates.Create(elementId: 1, typeId: 100, currentCode: "999"), StubPlanAction.Unchanged),
            Row(TestCandidates.Create(elementId: 2, typeId: 200, currentCode: "42"), StubPlanAction.KeepExisting),
            Row(TestCandidates.Create(elementId: 3, typeId: 300, writable: false), StubPlanAction.ReadOnly));

        var result = StubCodeResultBuilder.Build(plan, new Dictionary<long, StubWriteOutcome>());

        await Assert.That(result.Rows[0].Status).IsEqualTo(StubResultStatus.Unchanged);
        await Assert.That(result.Rows[0].Message).IsNull();
        await Assert.That(result.Rows[1].Status).IsEqualTo(StubResultStatus.KeepExisting);
        await Assert.That(result.Rows[1].Message).IsEqualTo("Код уже заполнен: «42».");
        await Assert.That(result.Rows[2].Status).IsEqualTo(StubResultStatus.ReadOnly);
        await Assert.That(result.Rows[2].Message).IsEqualTo("Параметр типа доступен только для чтения.");
    }

    [Test]
    public async Task NullArguments_ThrowArgumentNullException()
    {
        var plan = PlanWith(Row(TestCandidates.Create(), StubPlanAction.Write));

        await Assert.That(() => StubCodeResultBuilder.Build(null!, new Dictionary<long, StubWriteOutcome>()))
            .Throws<ArgumentNullException>();
        await Assert.That(() => StubCodeResultBuilder.Build(plan, null!)).Throws<ArgumentNullException>();
    }
}
