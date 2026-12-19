using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The code statuses of a matched pair: equal codes (including the empty ones) are no difference,
///     a changed, an appeared and a disappeared code are the three reported kinds.
/// </summary>
public sealed class CodeStatusTests
{
    private readonly ModelComparator _comparator = new();

    [Test]
    public async Task EqualCodesInDifferentCase_DoNotProduceARow()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", code: "AbC-01") },
            new[] { TestData.Snapshot(2, "uid-a", code: "aBc-01") });

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(0);
    }

    [Test]
    public async Task CodesWithSurroundingWhitespace_AreEqualAfterTrim()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", code: "  01.02  ") },
            new[] { TestData.Snapshot(2, "uid-a", code: "01.02") });

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(1);
    }

    [Test]
    public async Task BothCodesEmpty_DoNotProduceARow()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a") },
            new[] { TestData.Snapshot(2, "uid-a", code: "   ") });

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(0);
    }

    [Test]
    public async Task DifferentFilledCodes_ProduceCodeChangedWithTrimmedCodes()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", code: "  A  ") },
            new[] { TestData.Snapshot(2, "uid-a", code: " B ") });

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.CodeChanged);
        await Assert.That(row.Original).IsNotNull();
        await Assert.That(row.Modified).IsNotNull();
        await Assert.That(row.OriginalCode).IsEqualTo("A");
        await Assert.That(row.ModifiedCode).IsEqualTo("B");

        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(1);
    }

    [Test]
    public async Task CodeAppearingInTheNewModel_ProducesCodeAdded()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a") },
            new[] { TestData.Snapshot(2, "uid-a", code: "02.01") });

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.CodeAdded);
        await Assert.That(row.OriginalCode).IsEqualTo(string.Empty);
        await Assert.That(row.ModifiedCode).IsEqualTo("02.01");

        await Assert.That(report.Summary.CodeAddedCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(0);
        await Assert.That(report.Summary.CodeLostCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(1);
    }

    [Test]
    public async Task CodeDisappearingInTheNewModel_ProducesCodeLost()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", code: "02.01") },
            new[] { TestData.Snapshot(2, "uid-a") });

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.CodeLost);
        await Assert.That(row.OriginalCode).IsEqualTo("02.01");
        await Assert.That(row.ModifiedCode).IsEqualTo(string.Empty);

        await Assert.That(report.Summary.CodeLostCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(0);
        await Assert.That(report.Summary.CodeAddedCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(1);
    }

    [Test]
    public async Task WhitespaceOnlyCode_CountsAsNoCode()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", code: "   ") },
            new[] { TestData.Snapshot(2, "uid-a", code: "A") });

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        await Assert.That(report.Rows[0].Kind).IsEqualTo(ComparisonRowKind.CodeAdded);
        await Assert.That(report.Rows[0].OriginalCode).IsEqualTo(string.Empty);
        await Assert.That(report.Rows[0].ModifiedCode).IsEqualTo("A");
    }

    [Test]
    public async Task EveryCodeStatusAndTheEqualPairs_AreCountedExactlyOnce()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-same", code: "01"),
                TestData.Snapshot(2, "uid-case", code: "ABC"),
                TestData.Snapshot(3, "uid-changed", code: "old"),
                TestData.Snapshot(4, "uid-added"),
                TestData.Snapshot(5, "uid-lost", code: "old"),
                TestData.Snapshot(6, "uid-empty")
            },
            new[]
            {
                TestData.Snapshot(11, "uid-same", code: "01"),
                TestData.Snapshot(12, "uid-case", code: "abc"),
                TestData.Snapshot(13, "uid-changed", code: "new"),
                TestData.Snapshot(14, "uid-added", code: "new"),
                TestData.Snapshot(15, "uid-lost"),
                TestData.Snapshot(16, "uid-empty")
            });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(6);
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(3);
        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeAddedCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeLostCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(3);
        await Assert.That(report.Rows.Count).IsEqualTo(3);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("CodeChanged;CodeAdded;CodeLost");
    }
}
