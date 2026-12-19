using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     Geometry is a dimension of its own in the report: a changed geometry is a row even when the
///     code is equal, and a pair that changed both its code and its geometry is reported twice.
/// </summary>
public sealed class ModelComparatorGeometryTests
{
    private readonly ModelComparator _comparator = new();

    [Test]
    public async Task ChangedGeometryWithEqualCode_ProducesOneGeometryRow()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(10, "uid-a", code: "01", geometry: TestData.Geometry()) },
            new[] { TestData.Snapshot(20, "uid-a", code: "01", geometry: TestData.Geometry(minX: 2000, maxX: 3000)) });

        await Assert.That(report.Rows.Count).IsEqualTo(1);

        var row = report.Rows[0];
        await Assert.That(row.Kind).IsEqualTo(ComparisonRowKind.GeometryChanged);
        await Assert.That(row.GeometryState).IsEqualTo(GeometryState.Changed);
        await Assert.That(row.OriginalElementId).IsEqualTo(10L);
        await Assert.That(row.ModifiedElementId).IsEqualTo(20L);
        await Assert.That(row.OriginalCode).IsEqualTo("01");
        await Assert.That(row.ModifiedCode).IsEqualTo("01");
        await Assert.That(row.OriginalGeometry!.Bounds.MinX).IsEqualTo(0);
        await Assert.That(row.ModifiedGeometry!.Bounds.MinX).IsEqualTo(2000);

        var summary = report.Summary;
        await Assert.That(summary.GeometryChangedCount).IsEqualTo(1);
        await Assert.That(summary.GeometryEqualCount).IsEqualTo(0);
        await Assert.That(summary.GeometryUnavailableCount).IsEqualTo(0);
        await Assert.That(summary.CodeEqualCount).IsEqualTo(1);
        await Assert.That(summary.DifferenceCount).IsEqualTo(1);
    }

    [Test]
    public async Task ChangedCodeAndChangedGeometry_AreReportedTwice()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(10, "uid-a", code: "old", geometry: TestData.Geometry()) },
            new[] { TestData.Snapshot(20, "uid-a", code: "new", geometry: TestData.Geometry(volume: 0.5)) });

        await Assert.That(report.Rows.Count).IsEqualTo(2);
        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("CodeChanged;GeometryChanged");
        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(1);
        await Assert.That(report.Summary.GeometryChangedCount).IsEqualTo(1);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(2);
    }

    [Test]
    public async Task EqualGeometryProducesNoRowAndCountsThePair()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(10, "uid-a", code: "01", geometry: TestData.Geometry()) },
            new[] { TestData.Snapshot(20, "uid-a", code: "01", geometry: TestData.Geometry()) });

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Summary.GeometryChangedCount).IsEqualTo(0);
        await Assert.That(report.Summary.GeometryEqualCount).IsEqualTo(1);
        await Assert.That(report.Summary.GeometryUnavailableCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(0);
    }

    [Test]
    public async Task PairWithoutGeometryData_IsCountedAsUnavailable()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(10, "uid-a", code: "01") },
            new[] { TestData.Snapshot(20, "uid-a", code: "01") });

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Summary.GeometryChangedCount).IsEqualTo(0);
        await Assert.That(report.Summary.GeometryEqualCount).IsEqualTo(0);
        await Assert.That(report.Summary.GeometryUnavailableCount).IsEqualTo(1);
    }

    [Test]
    public async Task GeometryCounters_CoverEveryMatchedPair()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-equal", geometry: TestData.Geometry()),
                TestData.Snapshot(2, "uid-changed", geometry: TestData.Geometry()),
                TestData.Snapshot(3, "uid-unavailable")
            },
            new[]
            {
                TestData.Snapshot(11, "uid-equal", geometry: TestData.Geometry()),
                TestData.Snapshot(12, "uid-changed", geometry: TestData.Geometry(minY: 5000, maxY: 6000)),
                TestData.Snapshot(13, "uid-unavailable")
            });

        var summary = report.Summary;
        await Assert.That(summary.MatchedCount).IsEqualTo(3);
        await Assert.That(summary.GeometryEqualCount).IsEqualTo(1);
        await Assert.That(summary.GeometryChangedCount).IsEqualTo(1);
        await Assert.That(summary.GeometryUnavailableCount).IsEqualTo(1);
        await Assert.That(
                summary.GeometryEqualCount + summary.GeometryChangedCount + summary.GeometryUnavailableCount)
            .IsEqualTo(summary.MatchedCount);
    }

    [Test]
    public async Task GeometryRow_IsCountedByTheNewSideCategory()
    {
        var report = _comparator.Compare(
            new[] { TestData.Snapshot(1, "uid-a", category: "Стены", geometry: TestData.Geometry()) },
            new[] { TestData.Snapshot(2, "uid-a", category: "Перекрытия", geometry: TestData.Geometry(volume: 0.4)) });

        var category = report.Categories.Single(candidate => candidate.CategoryName == "Перекрытия");
        await Assert.That(category.GeometryChangedCount).IsEqualTo(1);
        await Assert.That(category.DifferenceCount).IsEqualTo(1);
        await Assert.That(report.Categories.Single(candidate => candidate.CategoryName == "Стены").DifferenceCount)
            .IsEqualTo(0);
    }

    [Test]
    public async Task GeometryRows_AreOrderedAfterTheCodeRows()
    {
        var report = _comparator.Compare(
            new[]
            {
                TestData.Snapshot(1, "uid-geometry", code: "01", geometry: TestData.Geometry()),
                TestData.Snapshot(2, "uid-code", code: "old", geometry: TestData.Geometry())
            },
            new[]
            {
                TestData.Snapshot(11, "uid-geometry", code: "01", geometry: TestData.Geometry(minZ: 3000, maxZ: 4000)),
                TestData.Snapshot(12, "uid-code", code: "new", geometry: TestData.Geometry())
            });

        await Assert.That(TestData.DescribeKinds(report)).IsEqualTo("CodeChanged;GeometryChanged");
    }

    [Test]
    public async Task Tolerance_PassedToTheComparison_IsApplied()
    {
        var original = new[] { TestData.Snapshot(1, "uid-a", geometry: TestData.Geometry()) };
        var moved = new[] { TestData.Snapshot(2, "uid-a", geometry: TestData.Geometry(minX: 5, maxX: 1005)) };

        var strict = _comparator.Compare(original, moved, geometryToleranceMillimeters: 1);
        var loose = _comparator.Compare(original, moved, geometryToleranceMillimeters: 5);

        await Assert.That(strict.Summary.GeometryChangedCount).IsEqualTo(1);
        await Assert.That(loose.Summary.GeometryChangedCount).IsEqualTo(0);
        await Assert.That(loose.Summary.GeometryEqualCount).IsEqualTo(1);
    }
}
