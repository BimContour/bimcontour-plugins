using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The matched pairs of a comparison run: every pair found by the unique id, both ids, the codes
///     and the deterministic order by category, family, type, name and unique id.
/// </summary>
public sealed class MatchedPairsTests
{
    private readonly ModelComparator _comparator = new();

    [Test]
    public async Task MatchedPairs_ContainEveryMatchedPairIncludingTheEqualCodes()
    {
        var original = new[]
        {
            TestData.Snapshot(1, "uid-a", code: "01"),
            TestData.Snapshot(2, "uid-b", code: "old"),
            TestData.Snapshot(3, "uid-c", code: "lost"),
            TestData.Snapshot(4, "uid-d"),
            TestData.Snapshot(5, "uid-only-original", code: "x")
        };
        var modified = new[]
        {
            TestData.Snapshot(11, "uid-a", code: "01"),
            TestData.Snapshot(12, "uid-b", code: "new"),
            TestData.Snapshot(13, "uid-c"),
            TestData.Snapshot(14, "uid-d"),
            TestData.Snapshot(15, "uid-only-modified", code: "y")
        };

        var report = _comparator.Compare(original, modified);

        await Assert.That(Uids(report)).IsEqualTo("uid-a;uid-b;uid-c;uid-d");
        await Assert.That(report.MatchedPairs.Count).IsEqualTo(4);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(report.MatchedPairs.Count);
        await Assert.That(report.MatchedPairs[0].OriginalElementId).IsEqualTo(1L);
        await Assert.That(report.MatchedPairs[0].ModifiedElementId).IsEqualTo(11L);
        await Assert.That(report.MatchedPairs[0].CodeMatched).IsTrue();
        await Assert.That(report.MatchedPairs[1].CodeMatched).IsFalse();
    }

    [Test]
    public async Task MatchedPairs_AreSortedByCategoryFamilyTypeNameThenUniqueId()
    {
        var (original, modified) = Sides(
            (1, 101, "uid-1", "Балки", "Сем-А", "Тип-А", "Имя-А"),
            (2, 102, "uid-2", "Стены", "Сем-А", "Тип-А", "Имя-А"),
            (3, 103, "uid-3", "Стены", "Сем-Б", "Тип-А", "Имя-А"),
            (4, 104, "uid-4", "Стены", "Сем-Б", "Тип-Б", "Имя-А"),
            (5, 105, "uid-5", "Стены", "Сем-Б", "Тип-Б", "Имя-Б"),
            (6, 106, "uid-b", "Стены", "Сем-Б", "Тип-Б", "Имя-Б"));

        var report = _comparator.Compare(original, modified);

        await Assert.That(Uids(report)).IsEqualTo("uid-1;uid-2;uid-3;uid-4;uid-5;uid-b");
    }

    [Test]
    public async Task MatchedPairsOrder_DoesNotDependOnTheInputOrder()
    {
        var (original, modified) = Sides(
            (1, 101, "uid-1", "Балки", "Сем-А", "Тип-А", "Имя-А"),
            (2, 102, "uid-2", "Стены", "Сем-А", "Тип-А", "Имя-А"),
            (3, 103, "uid-3", "Стены", "Сем-Б", "Тип-А", "Имя-А"),
            (4, 104, "uid-4", "Стены", "Сем-Б", "Тип-Б", "Имя-А"));

        var direct = _comparator.Compare(original, modified);
        var reversed = _comparator.Compare(original.Reverse().ToArray(), modified.Reverse().ToArray());

        await Assert.That(TestData.DescribePairs(reversed)).IsEqualTo(TestData.DescribePairs(direct));
    }

    [Test]
    public async Task MatchedPairs_AreOrderedByTheNewModelsDisplayFields()
    {
        // The old model's families are ordered against the new one's: the pair order follows the new
        // model, the way the table displays the pair.
        var original = new[]
        {
            TestData.Snapshot(1, "uid-1", family: "Сем-Я", type: "Тип-1"),
            TestData.Snapshot(2, "uid-2", family: "Сем-А", type: "Тип-1")
        };
        var modified = new[]
        {
            TestData.Snapshot(11, "uid-1", family: "Сем-А", type: "Тип-1"),
            TestData.Snapshot(12, "uid-2", family: "Сем-Я", type: "Тип-1")
        };

        var report = _comparator.Compare(original, modified);

        await Assert.That(Uids(report)).IsEqualTo("uid-1;uid-2");
    }

    [Test]
    public async Task MatchedPairs_ExcludeOnlySideElementsAndDuplicateUniqueIds()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-a"),
                TestData.Snapshot(2, "uid-a"),
                TestData.Snapshot(3, "uid-only-original")
            },
            new[]
            {
                TestData.Snapshot(11, "uid-a"),
                TestData.Snapshot(12, "uid-only-modified")
            });

        await Assert.That(report.MatchedPairs.Count).IsEqualTo(1);
        await Assert.That(Uids(report)).IsEqualTo("uid-a");
        await Assert.That(report.MatchedPairs[0].OriginalElementId).IsEqualTo(1L);
        await Assert.That(report.MatchedPairs[0].ModifiedElementId).IsEqualTo(11L);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(2);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
    }

    [Test]
    public async Task MatchedPairs_ExcludeElementsWithoutAUniqueId()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, string.Empty) },
            new[] { TestData.Snapshot(2, string.Empty) });

        await Assert.That(report.MatchedPairs).IsEmpty();
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
    }

    [Test]
    public async Task MatchedPairs_CodeMatchedOnlyWhenBothCodesAreFilledAndEqual()
    {
        var original = new[]
        {
            TestData.Snapshot(1, "uid-a", code: "ABC"),
            TestData.Snapshot(2, "uid-b", code: "old"),
            TestData.Snapshot(3, "uid-c"),
            TestData.Snapshot(4, "uid-d", code: "old"),
            TestData.Snapshot(5, "uid-e")
        };
        var modified = new[]
        {
            TestData.Snapshot(11, "uid-a", code: "abc"),
            TestData.Snapshot(12, "uid-b", code: "new"),
            TestData.Snapshot(13, "uid-c", code: "new"),
            TestData.Snapshot(14, "uid-d"),
            TestData.Snapshot(15, "uid-e")
        };

        var report = _comparator.Compare(original, modified);

        await Assert.That(string.Join(";", report.MatchedPairs.Select(pair => pair.CodeMatched)))
            .IsEqualTo("True;False;False;False;False");
    }

    [Test]
    public async Task SummaryMatchedCount_EqualsTheMatchedPairsCount_AndTheCategoryCounters()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-1", code: "01", category: "Стены"),
                TestData.Snapshot(2, "uid-2", code: "old", category: "Стены"),
                TestData.Snapshot(3, "uid-3", category: "Двери"),
                TestData.Snapshot(4, "uid-4", category: "Перекрытия")
            },
            new[]
            {
                TestData.Snapshot(11, "uid-1", code: "01", category: "Стены"),
                TestData.Snapshot(12, "uid-2", code: "new", category: "Стены"),
                TestData.Snapshot(13, "uid-3", code: "new", category: "Двери"),
                TestData.Snapshot(14, "uid-4", category: "Перекрытия")
            });

        await Assert.That(report.MatchedPairs.Count).IsEqualTo(4);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(report.MatchedPairs.Count);
        await Assert.That(report.Categories.Sum(category => category.MatchedCount))
            .IsEqualTo(report.MatchedPairs.Count);
    }

    private static string Uids(ComparisonReport report) =>
        string.Join(";", report.MatchedPairs.Select(pair => pair.UniqueId));

    private static (ElementSnapshot[] Original, ElementSnapshot[] Modified) Sides(
        params (long OriginalId, long ModifiedId, string UniqueId, string Category, string Family, string Type, string Name)[] rows) =>
        (
            rows.Select(row => TestData.Snapshot(
                row.OriginalId, row.UniqueId,
                category: row.Category, family: row.Family, type: row.Type, name: row.Name)).ToArray(),
            rows.Select(row => TestData.Snapshot(
                row.ModifiedId, row.UniqueId,
                category: row.Category, family: row.Family, type: row.Type, name: row.Name)).ToArray()
        );
}
