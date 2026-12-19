using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     Elements of the loaded links: a linked element is matched by the (source key, unique id) pair,
///     so it never pairs with an element of the compared model or of another link. The source travels
///     into the rows, the matched pairs and the counters, and it orders the report.
/// </summary>
public sealed class LinkedSourceTests
{
    private const string ArchitectureSource = "АР";
    private const string ArchitectureSourceName = "АР_Здание1";
    private const string StructuralSource = "КР";
    private const string StructuralSourceName = "КР_Каркас";

    private readonly ModelComparator _comparator = new();

    private static ElementSnapshot FromArchitectureLink(
        long elementId,
        string uniqueId,
        string? code = null,
        string category = TestData.DefaultCategory) =>
        TestData.Snapshot(
            elementId,
            uniqueId,
            code,
            category,
            sourceKey: ArchitectureSource,
            sourceName: ArchitectureSourceName);

    private static ElementSnapshot FromStructuralLink(
        long elementId,
        string uniqueId,
        string? code = null,
        string category = TestData.DefaultCategory) =>
        TestData.Snapshot(
            elementId,
            uniqueId,
            code,
            category,
            sourceKey: StructuralSource,
            sourceName: StructuralSourceName);

    private static string RowUids(ComparisonReport report) =>
        string.Join(";", report.Rows.Select(row => row.UniqueId));

    private static string PairUids(ComparisonReport report) =>
        string.Join(";", report.MatchedPairs.Select(pair => pair.UniqueId));

    /// <summary>Four removed elements: one of the compared model, two of «АР» and one of «КР».</summary>
    private static ElementSnapshot[] RemovedFromEverySource() =>
    [
        TestData.Snapshot(1, "uid-model"),
        FromArchitectureLink(2, "uid-ar-b"),
        FromArchitectureLink(3, "uid-ar-a"),
        FromStructuralLink(4, "uid-kr")
    ];

    [Test]
    public async Task Snapshot_TrimsTheSourceAndDerivesTheLinkFlag()
    {
        var linked = TestData.Snapshot(10, "uid-a", sourceKey: "  АР  ", sourceName: "  АР_Здание1  ");
        var own = TestData.Snapshot(11, "uid-b");

        await Assert.That(linked.SourceKey).IsEqualTo(ArchitectureSource);
        await Assert.That(linked.SourceName).IsEqualTo(ArchitectureSourceName);
        await Assert.That(linked.IsFromLink).IsTrue();
        await Assert.That(own.SourceKey).IsEqualTo(string.Empty);
        await Assert.That(own.SourceName).IsEqualTo(string.Empty);
        await Assert.That(own.IsFromLink).IsFalse();
    }

    [Test]
    public async Task ModelElementAndLinkedElementWithTheSameUniqueId_AreNotMatched()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(10, "uid-a", code: "01") },
            new[] { FromArchitectureLink(20, "uid-a", code: "01") });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.MatchedPairs).IsEmpty();
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(2);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInModified");

        var removed = report.Rows[0];
        await Assert.That(removed.UniqueId).IsEqualTo("uid-a");
        await Assert.That(removed.SourceKey).IsEqualTo(string.Empty);
        await Assert.That(removed.IsFromLink).IsFalse();

        var added = report.Rows[1];
        await Assert.That(added.UniqueId).IsEqualTo("uid-a");
        await Assert.That(added.SourceKey).IsEqualTo(ArchitectureSource);
        await Assert.That(added.SourceName).IsEqualTo(ArchitectureSourceName);
        await Assert.That(added.IsFromLink).IsTrue();
    }

    [Test]
    public async Task SameSourceKeyAndUniqueId_AreMatchedAndTheSourceTravelsIntoTheRowAndThePair()
    {
        // The old side carries untrimmed source fields: the snapshot trims them before matching.
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-model", code: "01"),
                TestData.Snapshot(
                    10,
                    "uid-ar",
                    code: "old",
                    sourceKey: "  АР  ",
                    sourceName: "  АР_Здание1  ")
            },
            new[]
            {
                TestData.Snapshot(2, "uid-model", code: "01"),
                FromArchitectureLink(20, "uid-ar", code: "new")
            });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(2);
        await Assert.That(report.MatchedPairs.Count).IsEqualTo(2);
        await Assert.That(report.Rows.Count).IsEqualTo(1);

        var modelPair = report.MatchedPairs[0];
        await Assert.That(modelPair.UniqueId).IsEqualTo("uid-model");
        await Assert.That(modelPair.SourceKey).IsEqualTo(string.Empty);
        await Assert.That(modelPair.SourceName).IsEqualTo(string.Empty);
        await Assert.That(modelPair.IsFromLink).IsFalse();

        var linkPair = report.MatchedPairs[1];
        await Assert.That(linkPair.UniqueId).IsEqualTo("uid-ar");
        await Assert.That(linkPair.SourceKey).IsEqualTo(ArchitectureSource);
        await Assert.That(linkPair.SourceName).IsEqualTo(ArchitectureSourceName);
        await Assert.That(linkPair.IsFromLink).IsTrue();
        await Assert.That(linkPair.CodeMatched).IsFalse();

        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.CodeChanged);
        await Assert.That(row.UniqueId).IsEqualTo("uid-ar");
        await Assert.That(row.SourceKey).IsEqualTo(ArchitectureSource);
        await Assert.That(row.SourceName).IsEqualTo(ArchitectureSourceName);
        await Assert.That(row.IsFromLink).IsTrue();
        await Assert.That(row.OriginalCode).IsEqualTo("old");
        await Assert.That(row.ModifiedCode).IsEqualTo("new");
        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(1);
    }

    [Test]
    public async Task TwoLinksWithTheSameUniqueId_AreNotMatched()
    {
        var report = _comparator.Compare(
            new[] { FromArchitectureLink(10, "uid-a", code: "01") },
            new[] { FromStructuralLink(20, "uid-a", code: "01") });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.MatchedPairs).IsEmpty();
        await Assert.That(report.Rows.Count).IsEqualTo(2);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInModified");
        await Assert.That(report.Rows[0].SourceKey).IsEqualTo(ArchitectureSource);
        await Assert.That(report.Rows[1].SourceKey).IsEqualTo(StructuralSource);
    }

    [Test]
    public async Task LinkMissingInTheNewModel_LeavesItsElementsOnlyInOriginal()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-model", code: "01"),
                FromArchitectureLink(10, "uid-ar-1", code: "01"),
                FromArchitectureLink(11, "uid-ar-2", code: "02")
            },
            new[] { TestData.Snapshot(2, "uid-model", code: "01") });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(2);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(0);
        await Assert.That(report.Rows.Count).IsEqualTo(2);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInOriginal");
        await Assert.That(report.Rows.All(row => row.IsFromLink)).IsTrue();
        await Assert.That(string.Join(";", report.Rows.Select(row => row.SourceKey)))
            .IsEqualTo(ArchitectureSource + ";" + ArchitectureSource);
        await Assert.That(RowUids(report)).IsEqualTo("uid-ar-1;uid-ar-2");
    }

    [Test]
    public async Task LinkedElementWithAnEmptyUniqueId_IsNotMatched()
    {
        var report = _comparator.Compare(
            new[] { FromArchitectureLink(10, string.Empty) },
            new[] { FromArchitectureLink(20, string.Empty) });

        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.MatchedPairs).IsEmpty();
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInModified");
        await Assert.That(report.Rows.All(row => row.IsFromLink)).IsTrue();
    }

    [Test]
    public async Task Rows_AreOrderedBySourceKeyInsideOneKind()
    {
        var report = _comparator.Compare(RemovedFromEverySource(), Array.Empty<ElementSnapshot>());

        // Ordinal: the empty key of the compared model first, then «АР» before «КР»; inside «АР»
        // the unique id decides.
        await Assert.That(RowUids(report)).IsEqualTo("uid-model;uid-ar-a;uid-ar-b;uid-kr");
        await Assert.That(string.Join(";", report.Rows.Select(row => row.SourceKey)))
            .IsEqualTo(string.Join(";", string.Empty, ArchitectureSource, ArchitectureSource, StructuralSource));
    }

    [Test]
    public async Task RowKindOutranksTheSourceOrder()
    {
        var report = _comparator.Compare(
            new[] { FromArchitectureLink(10, "uid-ar") },
            new[] { TestData.Snapshot(20, "uid-model") });

        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("OnlyInOriginal;OnlyInModified");
        await Assert.That(RowUids(report)).IsEqualTo("uid-ar;uid-model");
    }

    [Test]
    public async Task RowOrder_DoesNotDependOnTheInputOrder()
    {
        var original = RemovedFromEverySource();
        var direct = _comparator.Compare(original, Array.Empty<ElementSnapshot>());
        var reversed = _comparator.Compare(original.Reverse().ToArray(), Array.Empty<ElementSnapshot>());

        await Assert.That(TestData.Describe(reversed)).IsEqualTo(TestData.Describe(direct));
        await Assert.That(RowUids(reversed)).IsEqualTo("uid-model;uid-ar-a;uid-ar-b;uid-kr");
    }

    [Test]
    public async Task MatchedPairs_AreOrderedBySourceKeyAfterTheOwnModelPairs()
    {
        var original = new[]
        {
            FromStructuralLink(1, "uid-kr"),
            TestData.Snapshot(2, "uid-model"),
            FromArchitectureLink(3, "uid-ar")
        };
        var modified = new[]
        {
            FromStructuralLink(11, "uid-kr"),
            TestData.Snapshot(12, "uid-model"),
            FromArchitectureLink(13, "uid-ar")
        };

        var report = _comparator.Compare(original, modified);

        await Assert.That(report.MatchedPairs.Count).IsEqualTo(3);
        await Assert.That(PairUids(report)).IsEqualTo("uid-model;uid-ar;uid-kr");
        await Assert.That(string.Join(";", report.MatchedPairs.Select(pair => pair.SourceKey)))
            .IsEqualTo(string.Join(";", string.Empty, ArchitectureSource, StructuralSource));

        var reversed = _comparator.Compare(original.Reverse().ToArray(), modified.Reverse().ToArray());
        await Assert.That(TestData.DescribePairs(reversed)).IsEqualTo(TestData.DescribePairs(report));
    }

    [Test]
    public async Task SummaryAndCategoryCounters_IncludeTheElementsOfTheLinks()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-model", code: "01", category: "Стены"),
                FromArchitectureLink(2, "uid-ar", code: "01"),
                FromArchitectureLink(3, "uid-ar-only-old")
            },
            new[]
            {
                TestData.Snapshot(11, "uid-model", code: "01", category: "Стены"),
                FromArchitectureLink(12, "uid-ar", code: "01"),
                TestData.Snapshot(13, "uid-model-only-new", code: "x", category: "Двери")
            });

        var summary = report.Summary;
        await Assert.That(summary.OriginalElementCount).IsEqualTo(3);
        await Assert.That(summary.ModifiedElementCount).IsEqualTo(3);
        await Assert.That(summary.MatchedCount).IsEqualTo(2);
        await Assert.That(summary.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(summary.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(summary.CodeEqualCount).IsEqualTo(2);

        await Assert.That(TestData.DescribeCategories(report.Categories)).IsEqualTo(
            "Двери: o0 m1 p0 a0 b1 c0 d0 e0 x1;" +
            "Стены: o3 m2 p2 a1 b0 c0 d0 e0 x1");

        await Assert.That(report.Categories.Sum(category => category.OriginalCount)).IsEqualTo(3);
        await Assert.That(report.Categories.Sum(category => category.ModifiedCount)).IsEqualTo(3);
        await Assert.That(report.Categories.Sum(category => category.MatchedCount)).IsEqualTo(2);

        await Assert.That(report.Rows[0].UniqueId).IsEqualTo("uid-ar-only-old");
        await Assert.That(report.Rows[0].IsFromLink).IsTrue();
        await Assert.That(report.Rows[1].UniqueId).IsEqualTo("uid-model-only-new");
        await Assert.That(report.Rows[1].IsFromLink).IsFalse();
    }

    [Test]
    public async Task ComparisonRow_WithSidesFromDifferentSources_ThrowsArgumentException()
    {
        var model = TestData.Snapshot(1, "uid-a", code: "old");
        var architecture = FromArchitectureLink(2, "uid-a", code: "new");
        var structural = FromStructuralLink(3, "uid-a", code: "new");

        await Assert.That(() => new ComparisonRow(ComparisonRowKind.CodeChanged, model, architecture))
            .Throws<ArgumentException>();
        await Assert.That(() => new ComparisonRow(ComparisonRowKind.CodeChanged, architecture, model))
            .Throws<ArgumentException>();
        await Assert.That(() => new ComparisonRow(ComparisonRowKind.CodeChanged, architecture, structural))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task MatchedElementPair_WithSidesFromDifferentSources_ThrowsArgumentException()
    {
        var model = TestData.Snapshot(1, "uid-a");
        var architecture = FromArchitectureLink(2, "uid-a");
        var structural = FromStructuralLink(3, "uid-a");

        await Assert.That(() => new MatchedElementPair(model, architecture)).Throws<ArgumentException>();
        await Assert.That(() => new MatchedElementPair(architecture, model)).Throws<ArgumentException>();
        await Assert.That(() => new MatchedElementPair(architecture, structural)).Throws<ArgumentException>();
    }
}
