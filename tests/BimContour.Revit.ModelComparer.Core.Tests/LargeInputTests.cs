using System.Diagnostics;
using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     A Revit model can hold tens of thousands of elements per side; the comparison must stay an
///     O(n log n) run, not a pairwise scan, and the counters must still add up.
/// </summary>
public sealed class LargeInputTests
{
    private const int MatchedEqual = 25_000;
    private const int Changed = 5_000;
    private const int Added = 5_000;
    private const int Lost = 5_000;
    private const int OnlyInOriginal = 10_000;
    private const int OnlyInModified = 10_000;

    private const int PerSide = MatchedEqual + Changed + Added + Lost + OnlyInOriginal;

    [Test]
    public async Task FiftyThousandSnapshotsPerSide_CompleteQuicklyWithConsistentCounters()
    {
        var (original, modified) = BuildSides();
        await Assert.That(original.Length).IsEqualTo(PerSide);
        await Assert.That(modified.Length).IsEqualTo(PerSide);

        var stopwatch = Stopwatch.StartNew();
        var report = new ModelComparator().Compare(original, modified);
        stopwatch.Stop();

        var summary = report.Summary;
        await Assert.That(summary.OriginalElementCount).IsEqualTo(50_000);
        await Assert.That(summary.ModifiedElementCount).IsEqualTo(50_000);
        await Assert.That(summary.MatchedCount).IsEqualTo(40_000);
        await Assert.That(summary.OnlyInOriginalCount).IsEqualTo(10_000);
        await Assert.That(summary.OnlyInModifiedCount).IsEqualTo(10_000);
        await Assert.That(summary.CodeChangedCount).IsEqualTo(5_000);
        await Assert.That(summary.CodeAddedCount).IsEqualTo(5_000);
        await Assert.That(summary.CodeLostCount).IsEqualTo(5_000);
        await Assert.That(summary.CodeEqualCount).IsEqualTo(25_000);
        await Assert.That(summary.DifferenceCount).IsEqualTo(35_000);

        await Assert.That(report.Rows.Count).IsEqualTo(35_000);
        await Assert.That(report.Categories.Count).IsEqualTo(1);
        await Assert.That(report.MatchedPairs.Count).IsEqualTo(40_000);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(report.MatchedPairs.Count);

        // A pairwise scan of 50 000 × 50 000 elements would take far longer than this bound.
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(5));
    }

    private static (ElementSnapshot[] Original, ElementSnapshot[] Modified) BuildSides()
    {
        var original = new List<ElementSnapshot>(PerSide);
        var modified = new List<ElementSnapshot>(PerSide);
        var originalId = 1L;
        var modifiedId = 1L;

        for (var index = 0; index < MatchedEqual; index++)
        {
            var uniqueId = $"uid-equal-{index}";
            var code = $"code-{index}";
            original.Add(TestData.Snapshot(originalId++, uniqueId, code));
            modified.Add(TestData.Snapshot(modifiedId++, uniqueId, code));
        }

        for (var index = 0; index < Changed; index++)
        {
            var uniqueId = $"uid-changed-{index}";
            original.Add(TestData.Snapshot(originalId++, uniqueId, $"old-{index}"));
            modified.Add(TestData.Snapshot(modifiedId++, uniqueId, $"new-{index}"));
        }

        for (var index = 0; index < Added; index++)
        {
            var uniqueId = $"uid-added-{index}";
            original.Add(TestData.Snapshot(originalId++, uniqueId));
            modified.Add(TestData.Snapshot(modifiedId++, uniqueId, $"new-{index}"));
        }

        for (var index = 0; index < Lost; index++)
        {
            var uniqueId = $"uid-lost-{index}";
            original.Add(TestData.Snapshot(originalId++, uniqueId, $"old-{index}"));
            modified.Add(TestData.Snapshot(modifiedId++, uniqueId));
        }

        for (var index = 0; index < OnlyInOriginal; index++)
            original.Add(TestData.Snapshot(originalId++, $"uid-only-original-{index}"));

        for (var index = 0; index < OnlyInModified; index++)
            modified.Add(TestData.Snapshot(modifiedId++, $"uid-only-modified-{index}"));

        return (original.ToArray(), modified.ToArray());
    }
}
