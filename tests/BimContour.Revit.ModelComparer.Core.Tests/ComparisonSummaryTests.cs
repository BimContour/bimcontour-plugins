using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The run counters and the per-category breakdown: every comparison status is counted once,
///     the counters agree with the rows and the categories cover the union of both snapshots.
/// </summary>
public sealed class ComparisonSummaryTests
{
    private readonly ModelComparator _comparator = new();

    /// <summary>
    ///     Six elements on each side: one equal pair, one changed pair, one added pair, one lost pair
    ///     and two elements that exist in one model only. Categories: «Двери» (only code rows),
    ///     «Перекрытия» (only-side rows) and «Стены» (matched and only-side rows together).
    /// </summary>
    private static ComparisonReport MixedReport() => new ModelComparator().Compare(
        new[]
        {
            TestData.Snapshot(101, "uid-equal", code: "01", category: "Стены"),
            TestData.Snapshot(102, "uid-changed", code: "old", category: "Стены"),
            TestData.Snapshot(103, "uid-added", code: null, category: "Двери"),
            TestData.Snapshot(104, "uid-lost", code: "lost", category: "Двери"),
            TestData.Snapshot(105, "uid-only-original", category: "Стены"),
            TestData.Snapshot(106, "uid-only-original-other", category: "Перекрытия")
        },
        new[]
        {
            TestData.Snapshot(201, "uid-equal", code: "01", category: "Стены"),
            TestData.Snapshot(202, "uid-changed", code: "new", category: "Стены"),
            TestData.Snapshot(203, "uid-added", code: "added", category: "Двери"),
            TestData.Snapshot(204, "uid-lost", code: null, category: "Двери"),
            TestData.Snapshot(205, "uid-only-modified", category: "Стены"),
            TestData.Snapshot(206, "uid-only-modified-other", category: "Перекрытия")
        });

    [Test]
    public async Task Summary_CountsEveryStatusAndTheRows()
    {
        var report = MixedReport();
        var summary = report.Summary;

        await Assert.That(summary.OriginalElementCount).IsEqualTo(6);
        await Assert.That(summary.ModifiedElementCount).IsEqualTo(6);
        await Assert.That(summary.MatchedCount).IsEqualTo(4);
        await Assert.That(summary.OnlyInOriginalCount).IsEqualTo(2);
        await Assert.That(summary.OnlyInModifiedCount).IsEqualTo(2);
        await Assert.That(summary.CodeChangedCount).IsEqualTo(1);
        await Assert.That(summary.CodeAddedCount).IsEqualTo(1);
        await Assert.That(summary.CodeLostCount).IsEqualTo(1);
        await Assert.That(summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(summary.GeometryChangedCount).IsEqualTo(0);
        await Assert.That(summary.GeometryEqualCount).IsEqualTo(0);
        await Assert.That(summary.GeometryUnavailableCount).IsEqualTo(4);

        await Assert.That(summary.DifferenceCount).IsEqualTo(7);
        await Assert.That(report.Rows.Count).IsEqualTo(summary.DifferenceCount);
    }

    [Test]
    public async Task Summary_CountersAgreeWithEachOther()
    {
        var report = MixedReport();
        var summary = report.Summary;

        await Assert.That(summary.OriginalElementCount)
            .IsEqualTo(summary.MatchedCount + summary.OnlyInOriginalCount);
        await Assert.That(summary.ModifiedElementCount)
            .IsEqualTo(summary.MatchedCount + summary.OnlyInModifiedCount);
        await Assert.That(summary.MatchedCount).IsEqualTo(report.MatchedPairs.Count);
        await Assert.That(summary.MatchedCount).IsEqualTo(
            summary.CodeEqualCount + summary.CodeChangedCount + summary.CodeAddedCount + summary.CodeLostCount);
        await Assert.That(summary.MatchedCount).IsEqualTo(
            summary.GeometryEqualCount + summary.GeometryChangedCount + summary.GeometryUnavailableCount);
        await Assert.That(summary.DifferenceCount).IsEqualTo(
            summary.OnlyInOriginalCount + summary.OnlyInModifiedCount +
            summary.CodeChangedCount + summary.CodeAddedCount + summary.CodeLostCount +
            summary.GeometryChangedCount);
    }

    [Test]
    public async Task Categories_CoverTheUnionOfBothSnapshotsAndAreSortedOrdinal()
    {
        var report = MixedReport();

        await Assert.That(report.Categories.Count).IsEqualTo(3);
        await Assert.That(TestData.DescribeCategories(report.Categories)).IsEqualTo(
            "Двери: o2 m2 p2 a0 b0 c0 d1 e1 x2;" +
            "Перекрытия: o1 m1 p0 a1 b1 c0 d0 e0 x2;" +
            "Стены: o3 m3 p2 a1 b1 c1 d0 e0 x3");
    }

    [Test]
    public async Task Categories_CounterSumsAgreeWithTheSummary()
    {
        var report = MixedReport();
        var summary = report.Summary;

        await Assert.That(report.Categories.Sum(category => category.OriginalCount))
            .IsEqualTo(summary.OriginalElementCount);
        await Assert.That(report.Categories.Sum(category => category.ModifiedCount))
            .IsEqualTo(summary.ModifiedElementCount);
        await Assert.That(report.Categories.Sum(category => category.MatchedCount))
            .IsEqualTo(summary.MatchedCount);
        await Assert.That(report.Categories.Sum(category => category.OnlyInOriginalCount))
            .IsEqualTo(summary.OnlyInOriginalCount);
        await Assert.That(report.Categories.Sum(category => category.OnlyInModifiedCount))
            .IsEqualTo(summary.OnlyInModifiedCount);
        await Assert.That(report.Categories.Sum(category => category.CodeChangedCount))
            .IsEqualTo(summary.CodeChangedCount);
        await Assert.That(report.Categories.Sum(category => category.CodeAddedCount))
            .IsEqualTo(summary.CodeAddedCount);
        await Assert.That(report.Categories.Sum(category => category.CodeLostCount))
            .IsEqualTo(summary.CodeLostCount);
        await Assert.That(report.Categories.Sum(category => category.GeometryChangedCount))
            .IsEqualTo(summary.GeometryChangedCount);
        await Assert.That(report.Categories.Sum(category => category.DifferenceCount))
            .IsEqualTo(summary.DifferenceCount);
    }

    [Test]
    public async Task CategoryDifferenceCount_IsTheSumOfItsSixStatuses()
    {
        foreach (var category in MixedReport().Categories)
        {
            await Assert.That(category.DifferenceCount).IsEqualTo(
                category.OnlyInOriginalCount + category.OnlyInModifiedCount +
                category.CodeChangedCount + category.CodeAddedCount + category.CodeLostCount +
                category.GeometryChangedCount);
        }
    }

    [Test]
    public async Task MatchedPairWithDifferentCategories_IsCountedByTheNewSideCategory()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", category: "Стены") },
            new[] { TestData.Snapshot(2, "uid-a", category: "Перекрытия") });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(0);
        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.MatchedPairs.Count).IsEqualTo(1);

        await Assert.That(TestData.DescribeCategories(report.Categories)).IsEqualTo(
            "Перекрытия: o0 m1 p1 a0 b0 c0 d0 e0 x0;" +
            "Стены: o1 m0 p0 a0 b0 c0 d0 e0 x0");
        await Assert.That(report.Categories.Sum(category => category.MatchedCount)).IsEqualTo(1);
    }

    [Test]
    public async Task CategoryWithNoDifferences_IsStillListed()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", code: "01", category: "Стены") },
            new[] { TestData.Snapshot(2, "uid-a", code: "01", category: "Стены") });

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Categories.Count).IsEqualTo(1);
        await Assert.That(report.Categories[0].CategoryName).IsEqualTo("Стены");
        await Assert.That(report.Categories[0].OriginalCount).IsEqualTo(1);
        await Assert.That(report.Categories[0].ModifiedCount).IsEqualTo(1);
        await Assert.That(report.Categories[0].MatchedCount).IsEqualTo(1);
        await Assert.That(report.Categories[0].DifferenceCount).IsEqualTo(0);
    }
}
