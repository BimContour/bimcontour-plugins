using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Tests;

/// <summary>The user-facing labels and the one-line summaries of the check and of the run.</summary>
public sealed class StubCodeTextTests
{
    private static StubCodePlan BuildPlan()
    {
        var scan = new StubScanResult(
            new[]
            {
                TestCandidates.Create(elementId: 1, typeId: 100),
                TestCandidates.Create(elementId: 2, typeId: 100),
                TestCandidates.Create(elementId: 3, typeId: 200, currentCode: "42"),
                TestCandidates.Create(elementId: 4, typeId: 300, currentCode: "999"),
                TestCandidates.Create(elementId: 5, typeId: 400, writable: false)
            },
            elementsScanned: 10,
            elementsWithoutType: 1,
            elementsWithoutParameter: 2,
            elementsUnreadable: 3);
        return StubCodePlanner.Plan(scan, "999", false);
    }

    [Test]
    public async Task StatusLabels_AreRussian()
    {
        await Assert.That(StubCodeText.StatusLabel(StubResultStatus.Written)).IsEqualTo("Записано в тип");
        await Assert.That(StubCodeText.StatusLabel(StubResultStatus.Overwritten)).IsEqualTo("Перезаписано");
        await Assert.That(StubCodeText.StatusLabel(StubResultStatus.Unchanged)).IsEqualTo("Без изменений");
        await Assert.That(StubCodeText.StatusLabel(StubResultStatus.KeepExisting)).IsEqualTo("Код уже заполнен");
        await Assert.That(StubCodeText.StatusLabel(StubResultStatus.ReadOnly)).IsEqualTo("Только чтение");
        await Assert.That(StubCodeText.StatusLabel(StubResultStatus.MissingParameter)).IsEqualTo("Нет параметра типа");
        await Assert.That(StubCodeText.StatusLabel(StubResultStatus.Failed)).IsEqualTo("Ошибка");
    }

    [Test]
    public async Task PlanActionLabels_AreRussian()
    {
        await Assert.That(StubCodeText.PlanActionLabel(StubPlanAction.Write)).IsEqualTo("Будет записано");
        await Assert.That(StubCodeText.PlanActionLabel(StubPlanAction.Overwrite)).IsEqualTo("Будет перезаписано");
        await Assert.That(StubCodeText.PlanActionLabel(StubPlanAction.Unchanged)).IsEqualTo("Без изменений");
        await Assert.That(StubCodeText.PlanActionLabel(StubPlanAction.KeepExisting)).IsEqualTo("Код уже заполнен");
        await Assert.That(StubCodeText.PlanActionLabel(StubPlanAction.ReadOnly)).IsEqualTo("Только чтение");
    }

    [Test]
    public async Task ReasonLabels_AreRussian()
    {
        await Assert.That(StubCodeText.ReasonLabel(EmptyElementReason.NotVisibleIn3D)).IsEqualTo("Не отображается в 3D");
    }

    [Test]
    public async Task PlanSummary_ContainsScanAndPlanCounters()
    {
        var text = StubCodeText.PlanSummary(BuildPlan());

        const string expected =
            "Проверено элементов: 10, без типа: 1, без параметра кода: 2, геометрия не прочитана: 3. " +
            "Подходит элементов: 5, типов: 4: будет записано 2 элем. (1 тип.), будет перезаписано 0, " +
            "без изменений 1, код уже заполнен 1, только чтение 1.";
        await Assert.That(text).IsEqualTo(expected);
    }

    [Test]
    public async Task RunSummary_ContainsScanAndWriteCounters()
    {
        var plan = BuildPlan();
        var outcomes = new Dictionary<long, StubWriteOutcome> { [100] = StubWriteOutcome.Written };
        var result = StubCodeResultBuilder.Build(plan, outcomes);

        var text = StubCodeText.RunSummary(result);

        const string expected =
            "Проверено элементов: 10, без типа: 1, без параметра кода: 2, геометрия не прочитана: 3. " +
            "Записано: 2 элем. (1 тип.), перезаписано: 0 (0 тип.), без изменений: 1, код уже заполнен: 1, " +
            "только чтение: 1, нет параметра типа: 0, ошибок: 0.";
        await Assert.That(text).IsEqualTo(expected);
    }

    [Test]
    public async Task RunSummary_CountsProblems()
    {
        var planRows = new[]
        {
            new StubPlanRow(TestCandidates.Create(elementId: 1, typeId: 100), StubPlanAction.Write),
            new StubPlanRow(TestCandidates.Create(elementId: 2, typeId: 200, writable: false), StubPlanAction.ReadOnly)
        };
        var plan = new StubCodePlan(StubScanResult.Empty, planRows, Array.Empty<StubCodeTypeWrite>());
        var resultRows = new[]
        {
            new StubResultRow(planRows[0], StubResultStatus.Failed, null),
            new StubResultRow(planRows[1], StubResultStatus.ReadOnly, null)
        };
        var result = StubRunResult.From(plan, resultRows);

        var text = StubCodeText.RunSummary(result);

        await Assert.That(text).Contains("ошибок: 1");
        await Assert.That(text).Contains("только чтение: 1");
        await Assert.That(result.Summary.HasProblems).IsTrue();
    }

    [Test]
    public async Task NullArguments_ThrowArgumentNullException()
    {
        await Assert.That(() => StubCodeText.PlanSummary(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => StubCodeText.RunSummary(null!)).Throws<ArgumentNullException>();
    }
}
