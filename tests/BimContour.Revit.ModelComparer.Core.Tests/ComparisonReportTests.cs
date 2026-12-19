using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>The whole report: the empty run and the empty input lists.</summary>
public sealed class ComparisonReportTests
{
    private readonly ModelComparator _comparator = new();

    [Test]
    public async Task Empty_HasNoRowsNoCategoriesAndZeroCounters()
    {
        var report = ComparisonReport.Empty;

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Categories).IsEmpty();
        await Assert.That(report.MatchedPairs).IsEmpty();
        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(0);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(0);
        await Assert.That(report.Summary.MatchedCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInOriginalCount).IsEqualTo(0);
        await Assert.That(report.Summary.OnlyInModifiedCount).IsEqualTo(0);
        await Assert.That(report.Summary.CodeChangedCount).IsEqualTo(0);
        await Assert.That(report.Summary.CodeAddedCount).IsEqualTo(0);
        await Assert.That(report.Summary.CodeLostCount).IsEqualTo(0);
        await Assert.That(report.Summary.CodeEqualCount).IsEqualTo(0);
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(0);
    }

    [Test]
    public async Task Compare_OfTwoEmptyLists_ProducesAnEmptyReport()
    {
        var report = _comparator.Compare(Array.Empty<ElementSnapshot>(), Array.Empty<ElementSnapshot>());

        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.Categories).IsEmpty();
        await Assert.That(report.MatchedPairs).IsEmpty();
        await Assert.That(report.Summary.DifferenceCount).IsEqualTo(0);
        await Assert.That(report.Summary.OriginalElementCount).IsEqualTo(0);
        await Assert.That(report.Summary.ModifiedElementCount).IsEqualTo(0);
    }

    [Test]
    public async Task Compare_OfEmptyInputLists_DoesNotReturnNullCollections()
    {
        var report = _comparator.Compare(Array.Empty<ElementSnapshot>(), Array.Empty<ElementSnapshot>());

        await Assert.That(report.Rows).IsNotNull();
        await Assert.That(report.Summary).IsNotNull();
        await Assert.That(report.Categories).IsNotNull();
        await Assert.That(report.MatchedPairs).IsNotNull();
    }
}
