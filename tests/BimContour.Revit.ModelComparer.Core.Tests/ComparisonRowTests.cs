using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The fields of a report row: the row kind, the sides that exist, the ids and codes of both
///     models and the display fields (taken from the new model for a matched pair).
/// </summary>
public sealed class ComparisonRowTests
{
    private readonly ModelComparator _comparator = new();

    private static ComparisonReport BuildReport() => new ModelComparator().Compare(
        new[]
        {
            TestData.Snapshot(
                11, "uid-only-original", code: "O1",
                category: "Стены", family: "Сем-О", type: "Тип-О", name: "Имя-О", level: "Уровень-О"),
            TestData.Snapshot(
                33, "uid-changed", code: "A",
                category: "Стены", family: "СтароеСем", type: "СтарыйТип", name: "СтароеИмя", level: "СтарыйУровень"),
            TestData.Snapshot(
                44, "uid-added", code: null,
                category: "Стены", family: "СтароеСем", type: "СтарыйТип", name: "СтароеИмя", level: "СтарыйУровень"),
            TestData.Snapshot(
                55, "uid-lost", code: "E",
                category: "Стены", family: "СтароеСем", type: "СтарыйТип", name: "СтароеИмя", level: "СтарыйУровень")
        },
        new[]
        {
            TestData.Snapshot(
                22, "uid-only-modified", code: "N1",
                category: "Двери", family: "Сем-Н", type: "Тип-Н", name: "Имя-Н", level: "Уровень-Н"),
            TestData.Snapshot(
                66, "uid-changed", code: "B",
                category: "Стены", family: "НовоеСем", type: "НовыйТип", name: "НовоеИмя", level: "НовыйУровень"),
            TestData.Snapshot(
                77, "uid-added", code: "D",
                category: "Стены", family: "НовоеСем", type: "НовыйТип", name: "НовоеИмя", level: "НовыйУровень"),
            TestData.Snapshot(
                88, "uid-lost", code: null,
                category: "Стены", family: "НовоеСем", type: "НовыйТип", name: "НовоеИмя", level: "НовыйУровень")
        });

    [Test]
    public async Task Report_HasOneRowOfEachKind()
    {
        var report = BuildReport();

        await Assert.That(report.Rows.Count).IsEqualTo(5);
        await Assert.That(TestData.DescribeKinds(report))
            .IsEqualTo("OnlyInOriginal;OnlyInModified;CodeChanged;CodeAdded;CodeLost");
    }

    [Test]
    public async Task OnlyInOriginalRow_HasOnlyTheOriginalSide()
    {
        var row = BuildReport().Rows[0];

        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.OnlyInOriginal);
        await Assert.That(row.Original).IsNotNull();
        await Assert.That(row.Modified).IsNull();
        await Assert.That(row.UniqueId).IsEqualTo("uid-only-original");
        await Assert.That(row.OriginalElementId).IsEqualTo(11L);
        await Assert.That(row.ModifiedElementId).IsNull();
        await Assert.That(row.CategoryName).IsEqualTo("Стены");
        await Assert.That(row.FamilyName).IsEqualTo("Сем-О");
        await Assert.That(row.TypeName).IsEqualTo("Тип-О");
        await Assert.That(row.Name).IsEqualTo("Имя-О");
        await Assert.That(row.LevelName).IsEqualTo("Уровень-О");
        await Assert.That(row.OriginalCode).IsEqualTo("O1");
        await Assert.That(row.ModifiedCode).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task OnlyInModifiedRow_HasOnlyTheModifiedSide()
    {
        var row = BuildReport().Rows[1];

        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.OnlyInModified);
        await Assert.That(row.Original).IsNull();
        await Assert.That(row.Modified).IsNotNull();
        await Assert.That(row.UniqueId).IsEqualTo("uid-only-modified");
        await Assert.That(row.OriginalElementId).IsNull();
        await Assert.That(row.ModifiedElementId).IsEqualTo(22L);
        await Assert.That(row.CategoryName).IsEqualTo("Двери");
        await Assert.That(row.FamilyName).IsEqualTo("Сем-Н");
        await Assert.That(row.TypeName).IsEqualTo("Тип-Н");
        await Assert.That(row.Name).IsEqualTo("Имя-Н");
        await Assert.That(row.LevelName).IsEqualTo("Уровень-Н");
        await Assert.That(row.OriginalCode).IsEqualTo(string.Empty);
        await Assert.That(row.ModifiedCode).IsEqualTo("N1");
    }

    [Test]
    public async Task CodeChangedRow_HasBothSidesAndDisplayFieldsFromTheNewModel()
    {
        var row = BuildReport().Rows[2];

        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.CodeChanged);
        await Assert.That(row.Original).IsNotNull();
        await Assert.That(row.Modified).IsNotNull();
        await Assert.That(row.OriginalElementId).IsEqualTo(33L);
        await Assert.That(row.ModifiedElementId).IsEqualTo(66L);
        await Assert.That(row.OriginalCode).IsEqualTo("A");
        await Assert.That(row.ModifiedCode).IsEqualTo("B");

        // The display fields of a matched pair come from the new model, not from the old one.
        await Assert.That(row.CategoryName).IsEqualTo("Стены");
        await Assert.That(row.FamilyName).IsEqualTo("НовоеСем");
        await Assert.That(row.TypeName).IsEqualTo("НовыйТип");
        await Assert.That(row.Name).IsEqualTo("НовоеИмя");
        await Assert.That(row.LevelName).IsEqualTo("НовыйУровень");
    }

    [Test]
    public async Task CodeAddedRow_HasBothSidesAndOnlyTheNewCode()
    {
        var row = BuildReport().Rows[3];

        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.CodeAdded);
        await Assert.That(row.Original).IsNotNull();
        await Assert.That(row.Modified).IsNotNull();
        await Assert.That(row.OriginalElementId).IsEqualTo(44L);
        await Assert.That(row.ModifiedElementId).IsEqualTo(77L);
        await Assert.That(row.OriginalCode).IsEqualTo(string.Empty);
        await Assert.That(row.ModifiedCode).IsEqualTo("D");
        await Assert.That(row.FamilyName).IsEqualTo("НовоеСем");
    }

    [Test]
    public async Task CodeLostRow_HasBothSidesAndOnlyTheOldCode()
    {
        var row = BuildReport().Rows[4];

        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.CodeLost);
        await Assert.That(row.Original).IsNotNull();
        await Assert.That(row.Modified).IsNotNull();
        await Assert.That(row.OriginalElementId).IsEqualTo(55L);
        await Assert.That(row.ModifiedElementId).IsEqualTo(88L);
        await Assert.That(row.OriginalCode).IsEqualTo("E");
        await Assert.That(row.ModifiedCode).IsEqualTo(string.Empty);
        await Assert.That(row.FamilyName).IsEqualTo("НовоеСем");
    }

    [Test]
    public async Task RowSides_RespectTheirKind()
    {
        var report = BuildReport();

        foreach (var row in report.Rows)
        {
            switch (row.Kind)
            {
                case ComparisonRowKind.OnlyInOriginal:
                    await Assert.That(row.Original).IsNotNull();
                    await Assert.That(row.Modified).IsNull();
                    await Assert.That(row.OriginalElementId).IsNotNull();
                    await Assert.That(row.ModifiedElementId).IsNull();
                    break;
                case ComparisonRowKind.OnlyInModified:
                    await Assert.That(row.Original).IsNull();
                    await Assert.That(row.Modified).IsNotNull();
                    await Assert.That(row.OriginalElementId).IsNull();
                    await Assert.That(row.ModifiedElementId).IsNotNull();
                    break;
                default:
                    await Assert.That(row.Original).IsNotNull();
                    await Assert.That(row.Modified).IsNotNull();
                    await Assert.That(row.OriginalElementId).IsNotNull();
                    await Assert.That(row.ModifiedElementId).IsNotNull();
                    break;
            }
        }
    }

    [Test]
    public async Task EveryReportRow_IsCountedByTheSummary()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-only-original", code: "x") },
            new[] { TestData.Snapshot(2, "uid-only-modified", code: "x") });

        await Assert.That(report.Rows.Count).IsEqualTo(report.Summary.DifferenceCount);
        await Assert.That(report.Summary.OnlyInOriginalCount + report.Summary.OnlyInModifiedCount)
            .IsEqualTo(report.Rows.Count);
    }
}
