using BimContour.Revit.LinkedElementFinder.Core.Results;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class SearchSummaryCalculatorTests
{
    private static LinkedSearchRow Row(LinkedElementStatus status, long elementId = 1) =>
        new() { ElementId = elementId, Status = status };

    [Test]
    public async Task CountsEveryStatusSeparately()
    {
        // The status line distinguishes «не найдено» from «ошибка», so they are counted separately;
        // an element without geometry is still a find and belongs in «Найдено».
        var rows = new[]
        {
            Row(LinkedElementStatus.Found),
            Row(LinkedElementStatus.FoundWithoutGeometry),
            Row(LinkedElementStatus.NotFound),
            Row(LinkedElementStatus.Error)
        };

        var summary = SearchSummaryCalculator.Calculate(rows, requested: 3, unloadedSources: 1);

        await Assert.That(summary.Found).IsEqualTo(2);
        await Assert.That(summary.NotFound).IsEqualTo(1);
        await Assert.That(summary.Errors).IsEqualTo(1);
        await Assert.That(summary.Rows).IsEqualTo(4);
    }

    [Test]
    public async Task CarriesRequestedAndUnloadedSourceCounters()
    {
        var summary = SearchSummaryCalculator.Calculate([], requested: 42, unloadedSources: 3);

        await Assert.That(summary.Requested).IsEqualTo(42);
        await Assert.That(summary.UnloadedSources).IsEqualTo(3);
        await Assert.That(summary.Found).IsEqualTo(0);
        await Assert.That(summary.NotFound).IsEqualTo(0);
        await Assert.That(summary.Errors).IsEqualTo(0);
        await Assert.That(summary.Rows).IsEqualTo(0);
    }

    [Test]
    public async Task ManyRowsAcrossSources_AreSummedByStatus()
    {
        var rows = new[]
        {
            Row(LinkedElementStatus.Found, 10),
            Row(LinkedElementStatus.Found, 11),
            Row(LinkedElementStatus.Found, 12),
            Row(LinkedElementStatus.NotFound, 77),
            Row(LinkedElementStatus.Error, 88),
            Row(LinkedElementStatus.Error, 89)
        };

        var summary = SearchSummaryCalculator.Calculate(rows, requested: 6, unloadedSources: 0);

        await Assert.That(summary.Found).IsEqualTo(3);
        await Assert.That(summary.NotFound).IsEqualTo(1);
        await Assert.That(summary.Errors).IsEqualTo(2);
        await Assert.That(summary.Rows).IsEqualTo(6);
    }

    [Test]
    public async Task Rows_EqualsFoundPlusNotFoundPlusErrors()
    {
        var rows = new[]
        {
            Row(LinkedElementStatus.FoundWithoutGeometry),
            Row(LinkedElementStatus.NotFound),
            Row(LinkedElementStatus.NotFound),
            Row(LinkedElementStatus.Error)
        };

        var summary = SearchSummaryCalculator.Calculate(rows, requested: 3, unloadedSources: 0);

        await Assert.That(summary.Rows).IsEqualTo(summary.Found + summary.NotFound + summary.Errors);
        await Assert.That(summary.Rows).IsEqualTo(4);
    }
}
