using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     Pairing of the two snapshots by <see cref="ElementSnapshot.UniqueId" /> and the counters that
///     follow from it: pairs, elements only in the old model and elements only in the new model.
/// </summary>
public sealed class ModelComparatorMatchingTests
{
    private readonly ModelComparator _comparator = new();

    [Test]
    public async Task MatchedPairWithEqualCode_ProducesNoRowAndCountsThePair()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(10, "uid-a", code: "01.02") },
            new[] { TestData.Snapshot(20, "uid-a", code: "01.02") });

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.MatchedPairs.Count).IsEqualTo(1);
        await Assert.That(report.MatchedPairs[0].UniqueId).IsEqualTo("uid-a");
        await Assert.That(report.MatchedPairs[0].CodeMatched).IsTrue();
        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(1);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(1);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(0);
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(0);
    }

    [Test]
    public async Task ElementOnlyInOriginal_ProducesOneOnlyInOriginalRow()
    {
        var original = TestData.Snapshot(
            10,
            "uid-a",
            code: "01.02",
            category: "Стены",
            family: "Семейство",
            type: "Тип",
            name: "Имя",
            level: "Уровень 1");

        var report = _comparator.Compare(new[] { original }, Array.Empty<ElementSnapshot>());

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.OnlyInOriginal);
        await Assert.That(row.Original).IsNotNull();
        await Assert.That(row.Modified).IsNull();
        await Assert.That(row.UniqueId).IsEqualTo("uid-a");
        await Assert.That(row.OriginalElementId).IsEqualTo(10L);
        await Assert.That(row.ModifiedElementId).IsNull();
        await Assert.That(row.OriginalCode).IsEqualTo("01.02");
        await Assert.That(row.ModifiedCode).IsEqualTo(string.Empty);

        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(1);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(0);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(1);
    }

    [Test]
    public async Task ElementOnlyInModified_ProducesOneOnlyInModifiedRow()
    {
        var modified = TestData.Snapshot(20, "uid-b", code: "02.01");

        var report = _comparator.Compare(Array.Empty<ElementSnapshot>(), new[] { modified });

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.OnlyInModified);
        await Assert.That(row.Original).IsNull();
        await Assert.That(row.Modified).IsNotNull();
        await Assert.That(row.UniqueId).IsEqualTo("uid-b");
        await Assert.That(row.OriginalElementId).IsNull();
        await Assert.That(row.ModifiedElementId).IsEqualTo(20L);
        await Assert.That(row.OriginalCode).IsEqualTo(string.Empty);
        await Assert.That(row.ModifiedCode).IsEqualTo("02.01");

        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(0);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(1);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(1);
    }

    [Test]
    public async Task PairPlusOneOnlyOnEachSide_CountsMatchedAndBothOnlyCounters()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-pair", code: "x"), TestData.Snapshot(2, "uid-old-only", code: "x") },
            new[] { TestData.Snapshot(3, "uid-pair", code: "x"), TestData.Snapshot(4, "uid-new-only", code: "x") });

        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(2);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(2);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(2);
        await Assert.That(report.Rows.Count).IsEqualTo(2);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInModified");
    }

    [Test]
    public async Task NullOriginalList_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparator.Compare(null!, Array.Empty<ElementSnapshot>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task NullModifiedList_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparator.Compare(Array.Empty<ElementSnapshot>(), null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task DuplicateUniqueIdInOriginal_FirstOccurrenceWinsAndTheDuplicateIsOnlyInOriginal()
    {
        var first = TestData.Snapshot(1, "uid-a", code: "first");
        var duplicate = TestData.Snapshot(2, "uid-a", code: "second");

        var report = _comparator.Compare(new[] { first, duplicate }, new[] { TestData.Snapshot(3, "uid-a", code: "first") });

        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(2);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(1);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.MatchedPairs.Count).IsEqualTo(1);
        await Assert.That(report.MatchedPairs[0].UniqueId).IsEqualTo("uid-a");
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(1);

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.OnlyInOriginal);
        await Assert.That(row.OriginalElementId).IsEqualTo(2L);
        await Assert.That(row.OriginalCode).IsEqualTo("second");
    }

    [Test]
    public async Task DuplicateUniqueIdInModified_FirstOccurrenceWinsAndTheDuplicateIsOnlyInModified()
    {
        var first = TestData.Snapshot(2, "uid-a", code: "first");
        var duplicate = TestData.Snapshot(3, "uid-a", code: "second");

        var report = _comparator.Compare(new[] { TestData.Snapshot(1, "uid-a", code: "first") }, new[] { first, duplicate });

        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(1);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(2);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(1);

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.OnlyInModified);
        await Assert.That(row.ModifiedElementId).IsEqualTo(3L);
        await Assert.That(row.ModifiedCode).IsEqualTo("second");
    }

    [Test]
    public async Task EmptyUniqueId_IsNotMatched_EachSideGetsAnOnlyRow()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, string.Empty, code: "A") },
            new[] { TestData.Snapshot(2, string.Empty, code: "A") });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.MatchedPairs).IsEmpty();
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(2);

        await Assert.That(report.Rows.Count).IsEqualTo(2);
        await Assert.That(report.Rows[0].Kind).IsEqualTo(ComparisonRowKind.OnlyInOriginal);
        await Assert.That(report.Rows[1].Kind).IsEqualTo(ComparisonRowKind.OnlyInModified);
        await Assert.That(report.Rows[0].UniqueId).IsEqualTo(string.Empty);
        await Assert.That(report.Rows[1].UniqueId).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task TwoDifferentUniqueIdsOnBothSides_AreNeverPaired()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-old", code: "x") },
            new[] { TestData.Snapshot(2, "uid-new", code: "x") });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInModified");
    }

    [Test]
    public async Task DuplicateUniqueIdWithoutCounterpart_ProducesOneOnlyRowPerElement()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a"), TestData.Snapshot(2, "uid-a") },
            Array.Empty<ElementSnapshot>());

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(2);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(2);
        await Assert.That(report.Rows.Count).IsEqualTo(2);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInOriginal");
        await Assert.That(report.Rows.Select(row => row.OriginalElementId).ToArray())
            .IsEquivalentTo(new long?[] { 1L, 2L });
    }

    [Test]
    public async Task DuplicateUniqueIdOnBothSides_FirstOccurrencesArePairedTheRestAreOnlyRows()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a"), TestData.Snapshot(2, "uid-a") },
            new[]
            {
                TestData.Snapshot(11, "uid-a"),
                TestData.Snapshot(12, "uid-a"),
                TestData.Snapshot(13, "uid-b")
            });

        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(2);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(3);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(2);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(3);
        await Assert.That(report.Rows.Count).IsEqualTo(3);
        await Assert.That(TestData.DescribeKinds(report))
            .IsEqualTo("OnlyInOriginal;OnlyInModified;OnlyInModified");
    }

    [Test]
    public async Task ShuffledInput_ProducesTheSameRowsAndCounters()
    {
        var original = new[]
        {
            TestData.Snapshot(1, "uid-same", code: "01"),
            TestData.Snapshot(2, "uid-changed", code: "old"),
            TestData.Snapshot(3, "uid-added"),
            TestData.Snapshot(4, "uid-only-original", code: "x")
        };
        var modified = new[]
        {
            TestData.Snapshot(11, "uid-same", code: "01"),
            TestData.Snapshot(12, "uid-changed", code: "new"),
            TestData.Snapshot(13, "uid-added", code: "new"),
            TestData.Snapshot(14, "uid-only-modified", code: "x")
        };

        var direct = _comparator.Compare(original, modified);
        var shuffled = _comparator.Compare(original.Reverse().ToArray(), modified.Reverse().ToArray());

        await Assert.That(TestData.Describe(shuffled)).IsEqualTo(TestData.Describe(direct));
        await Assert.That(shuffled.Summary.DifferenceCount).IsEqualTo(direct.Summary.DifferenceCount);
        await Assert.That(shuffled.Summary.MatchedCount).IsEqualTo(direct.Summary.MatchedCount);
        await Assert.That(shuffled.Summary.OnlyInOriginalCount).IsEqualTo(direct.Summary.OnlyInOriginalCount);
        await Assert.That(shuffled.Summary.OnlyInModifiedCount).IsEqualTo(direct.Summary.OnlyInModifiedCount);
    }
}
