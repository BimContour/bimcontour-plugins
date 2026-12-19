using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The display order of the rows: kind first (removed, added, changed, appeared, disappeared),
///     then category, family, type and unique id (ordinal). The order must not depend on the input order.
/// </summary>
public sealed class RowOrderTests
{
    private readonly ModelComparator _comparator = new();

    private static ElementSnapshot[] Original() =>
    [
        // Only in the old model: one category «Балки», two categories «Стены» ordered by family.
        TestData.Snapshot(1, "uid-b", category: "Стены", family: "Сем-А", type: "Тип-2"),
        TestData.Snapshot(2, "uid-a", category: "Стены", family: "Сем-Б", type: "Тип-1"),
        TestData.Snapshot(3, "uid-c", category: "Балки", family: "Сем-В", type: "Тип-3"),

        // Code differences: the old display fields are deliberately ordered against the new ones.
        TestData.Snapshot(10, "uid-f2", code: "old", category: "Стены", family: "Сем-Я", type: "Тип-2"),
        TestData.Snapshot(11, "uid-f1", code: "old", category: "Стены", family: "Сем-Я", type: "Тип-2"),
        TestData.Snapshot(12, "uid-g", code: null, category: "Стены"),
        TestData.Snapshot(13, "uid-h", code: "x", category: "Стены")
    ];

    private static ElementSnapshot[] Modified() =>
    [
        // Only in the new model: ordered by type inside the same family.
        TestData.Snapshot(20, "uid-d", category: "Стены", family: "Сем-А", type: "Тип-2"),
        TestData.Snapshot(21, "uid-e", category: "Стены", family: "Сем-А", type: "Тип-1"),

        // Code differences: the new display fields are equal, so the unique id decides.
        TestData.Snapshot(30, "uid-f2", code: "new", category: "Стены", family: "Сем-А", type: "Тип-1"),
        TestData.Snapshot(31, "uid-f1", code: "new", category: "Стены", family: "Сем-А", type: "Тип-1"),
        TestData.Snapshot(32, "uid-g", code: "new", category: "Стены"),
        TestData.Snapshot(33, "uid-h", code: null, category: "Стены")
    ];

    private static string Order(ComparisonReport report) =>
        string.Join(";", report.Rows.Select(row => $"{row.Kind}:{row.UniqueId}"));

    [Test]
    public async Task Rows_AreOrderedByKindThenCategoryThenFamilyThenTypeThenUniqueId()
    {
        var report = _comparator.Compare(Original(), Modified());

        await Assert.That(Order(report)).IsEqualTo(
            "OnlyInOriginal:uid-c;" + // «Балки» sorts before «Стены»
            "OnlyInOriginal:uid-b;" + // same category, family «Сем-А» before «Сем-Б»
            "OnlyInOriginal:uid-a;" +
            "OnlyInModified:uid-e;" + // same category and family, type «Тип-1» before «Тип-2»
            "OnlyInModified:uid-d;" +
            "CodeChanged:uid-f1;" + // new display fields are equal, so the unique id decides
            "CodeChanged:uid-f2;" +
            "CodeAdded:uid-g;" +
            "CodeLost:uid-h");
    }

    [Test]
    public async Task RowOrder_DoesNotDependOnTheInputOrder()
    {
        var direct = _comparator.Compare(Original(), Modified());
        var reversed = _comparator.Compare(Original().Reverse().ToArray(), Modified().Reverse().ToArray());
        var rotated = _comparator.Compare(
            Original().Skip(3).Concat(Original().Take(3)).ToArray(),
            Modified().Skip(2).Concat(Modified().Take(2)).ToArray());

        await Assert.That(TestData.Describe(reversed)).IsEqualTo(TestData.Describe(direct));
        await Assert.That(TestData.Describe(rotated)).IsEqualTo(TestData.Describe(direct));
    }

    [Test]
    public async Task Categories_AreSortedByNameOrdinal()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-1", category: "а"),
                TestData.Snapshot(2, "uid-2", category: "Б")
            },
            new[]
            {
                TestData.Snapshot(11, "uid-1", category: "а"),
                TestData.Snapshot(12, "uid-2", category: "Б")
            });

        // Ordinal: 'Б' (U+0411) sorts before 'а' (U+0430); a culture-aware sort would put «а» first.
        await Assert.That(string.Join(";", report.Categories.Select(category => category.CategoryName)))
            .IsEqualTo("Б;а");
    }
}
