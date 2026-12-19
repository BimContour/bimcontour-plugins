using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Core.Summary;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The exact one-line summary of the spec: one fixed wording, the « · » separator and numbers
///     without group separators, including the zero counters of an empty run.
/// </summary>
public sealed class ComparisonSummaryTextTests
{
    // The spec example, letter for letter (separator: space, U+00B7, space).
    private const string SpecExampleLine =
        "В старой модели: 1200 · в новой: 1210 · сопоставлено: 1150 · только в старой: 50 · " +
        "только в новой: 60 · код изменился: 7 · код появился: 2 · код пропал: 1 · геометрия изменилась: 0";

    /// <summary>
    ///     The spec's example numbers: 1200 elements in the old model and 1210 in the new one, 1150
    ///     matched pairs, 50 removed and 60 added elements, 7 changed, 2 appeared and 1 disappeared code.
    /// </summary>
    private static ComparisonReport SpecExampleReport()
    {
        var original = new List<ElementSnapshot>(1200);
        var modified = new List<ElementSnapshot>(1210);

        for (var index = 0; index < 1140; index++)
        {
            var uniqueId = $"uid-equal-{index}";
            var code = $"code-{index}";
            original.Add(TestData.Snapshot(10000 + index, uniqueId, code));
            modified.Add(TestData.Snapshot(20000 + index, uniqueId, code));
        }

        for (var index = 0; index < 7; index++)
        {
            original.Add(TestData.Snapshot(30000 + index, $"uid-changed-{index}", $"old-{index}"));
            modified.Add(TestData.Snapshot(40000 + index, $"uid-changed-{index}", $"new-{index}"));
        }

        for (var index = 0; index < 2; index++)
        {
            original.Add(TestData.Snapshot(50000 + index, $"uid-added-{index}"));
            modified.Add(TestData.Snapshot(60000 + index, $"uid-added-{index}", $"new-{index}"));
        }

        original.Add(TestData.Snapshot(70000, "uid-lost", "old"));
        modified.Add(TestData.Snapshot(80000, "uid-lost"));

        for (var index = 0; index < 50; index++)
            original.Add(TestData.Snapshot(90000 + index, $"uid-only-original-{index}"));

        for (var index = 0; index < 60; index++)
            modified.Add(TestData.Snapshot(95000 + index, $"uid-only-modified-{index}"));

        return new ModelComparator().Compare(original, modified);
    }

    [Test]
    public async Task Format_OfTheSpecExample_IsTheSpecLine()
    {
        var summary = SpecExampleReport().Summary;

        await Assert.That(summary.OriginalElementCount).IsEqualTo(1200);
        await Assert.That(summary.ModifiedElementCount).IsEqualTo(1210);
        await Assert.That(summary.MatchedCount).IsEqualTo(1150);
        await Assert.That(summary.OnlyInOriginalCount).IsEqualTo(50);
        await Assert.That(summary.OnlyInModifiedCount).IsEqualTo(60);
        await Assert.That(summary.CodeChangedCount).IsEqualTo(7);
        await Assert.That(summary.CodeAddedCount).IsEqualTo(2);
        await Assert.That(summary.CodeLostCount).IsEqualTo(1);

        await Assert.That(ComparisonSummaryText.Format(summary)).IsEqualTo(SpecExampleLine);
    }

    [Test]
    public async Task Format_OfEmptyReport_ShowsZeroesWithoutGroupSeparators()
    {
        await Assert.That(ComparisonSummaryText.Format(ComparisonReport.Empty.Summary)).IsEqualTo(
            "В старой модели: 0 · в новой: 0 · сопоставлено: 0 · только в старой: 0 · " +
            "только в новой: 0 · код изменился: 0 · код появился: 0 · код пропал: 0 · геометрия изменилась: 0");
    }

    [Test]
    public async Task Format_WithOnlyOriginalElements_ShowsZeroesWhereNothingHappened()
    {
        var report = new ModelComparator().Compare(
            new[] { TestData.Snapshot(1, "uid-1"), TestData.Snapshot(2, "uid-2") },
            Array.Empty<ElementSnapshot>());

        await Assert.That(ComparisonSummaryText.Format(report.Summary)).IsEqualTo(
            "В старой модели: 2 · в новой: 0 · сопоставлено: 0 · только в старой: 2 · " +
            "только в новой: 0 · код изменился: 0 · код появился: 0 · код пропал: 0 · геометрия изменилась: 0");
    }

    [Test]
    public async Task Format_UsesInvariantNumbers()
    {
        // A four-digit counter must not gain a group separator in any current culture.
        var original = Enumerable.Range(1, 1200)
            .Select(index => TestData.Snapshot(index, $"uid-{index}", code: "01"))
            .ToArray();
        var modified = Enumerable.Range(1, 1200)
            .Select(index => TestData.Snapshot(5000 + index, $"uid-{index}", code: "01"))
            .ToArray();

        var report = new ModelComparator().Compare(original, modified);

        await Assert.That(ComparisonSummaryText.Format(report.Summary)).IsEqualTo(
            "В старой модели: 1200 · в новой: 1200 · сопоставлено: 1200 · только в старой: 0 · " +
            "только в новой: 0 · код изменился: 0 · код появился: 0 · код пропал: 0 · геометрия изменилась: 0");
    }
}
