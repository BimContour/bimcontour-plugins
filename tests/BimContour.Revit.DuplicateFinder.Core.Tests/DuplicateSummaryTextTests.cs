using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Summary;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

public sealed class DuplicateSummaryTextTests
{
    // The spec fixes the whole line, including the « · » separator (space, U+00B7, space).
    private const string FullSummary =
        "Проверено элементов: 540 · пропущено без геометрии: 3 · групп дублей: 2 · лишних элементов: 3";

    private const string NoSkippedSummary = "Проверено элементов: 540 · групп дублей: 2 · лишних элементов: 3";
    private const string NoDuplicatesSummary = "Проверено элементов: 540 · дублей не найдено";

    /// <summary>Two groups with 2 and 3 members: DuplicateCount = 5 members - 2 groups = 3.</summary>
    private static DuplicateReport ReportWithGroups(int elementCount, int elementsWithoutGeometry) => new(
        new[] { TestData.Cluster(1, 10, 20), TestData.Cluster(2, 30, 40, 50) },
        elementCount,
        elementsWithoutGeometry);

    [Test]
    public async Task Format_OfTheV2Example_IsTheSpecLine()
    {
        // The v2 contract fixes this whole line: 620 elements checked, 3 skipped without geometry, 2 groups
        // (one of them nested) and 3 superfluous elements.
        var report = new DuplicateReport(
            new[] { TestData.Cluster(1, 10, 20), TestData.NestedCluster(2, 30, 40, 50) },
            elementCount: 620,
            elementsWithoutGeometry: 3);

        await Assert.That(DuplicateSummaryText.Format(report)).IsEqualTo(
            "Проверено элементов: 620 · пропущено без геометрии: 3 · групп дублей: 2 (из них вложенных: 1) · лишних элементов: 3");
    }

    [Test]
    public async Task Format_WithSkippedElementsAndGroups_IsTheSpecLine()
    {
        var text = DuplicateSummaryText.Format(ReportWithGroups(elementCount: 540, elementsWithoutGeometry: 3));

        await Assert.That(text).IsEqualTo(FullSummary);
    }

    [Test]
    public async Task Format_WithoutSkippedElements_OmitsTheSkippedPart()
    {
        var text = DuplicateSummaryText.Format(ReportWithGroups(elementCount: 540, elementsWithoutGeometry: 0));

        await Assert.That(text).IsEqualTo(NoSkippedSummary);
    }

    [Test]
    public async Task Format_WithoutDuplicates_SaysThatNoneWereFound()
    {
        var report = new DuplicateReport(
            Array.Empty<DuplicateCluster>(), elementCount: 540, elementsWithoutGeometry: 0);

        await Assert.That(DuplicateSummaryText.Format(report)).IsEqualTo(NoDuplicatesSummary);
    }

    [Test]
    public async Task Format_WithoutDuplicatesButWithSkippedElements_KeepsTheSkippedCounter()
    {
        var report = new DuplicateReport(
            Array.Empty<DuplicateCluster>(), elementCount: 540, elementsWithoutGeometry: 3);

        await Assert.That(DuplicateSummaryText.Format(report))
            .IsEqualTo("Проверено элементов: 540 · пропущено без геометрии: 3 · дублей не найдено");
    }

    [Test]
    public async Task Format_OfEmptyReport_ShowsZeroElementsAndNoDuplicates()
    {
        await Assert.That(DuplicateSummaryText.Format(DuplicateReport.Empty))
            .IsEqualTo("Проверено элементов: 0 · дублей не найдено");
    }

    [Test]
    public async Task Format_WithNestedGroups_MarksTheNestedShare()
    {
        var report = new DuplicateReport(
            new[] { TestData.Cluster(1, 10, 20), TestData.NestedCluster(2, 30, 40, 50) },
            elementCount: 5,
            elementsWithoutGeometry: 0);

        await Assert.That(DuplicateSummaryText.Format(report))
            .IsEqualTo("Проверено элементов: 5 · групп дублей: 2 (из них вложенных: 1) · лишних элементов: 3");
    }

    [Test]
    public async Task Format_OfOneCluster_PluralisesWithTheActualCounters()
    {
        // One group of two elements: one superfluous element, no skipped elements.
        var report = new DuplicateReport(
            new[] { TestData.Cluster(1, 10, 20) }, elementCount: 2, elementsWithoutGeometry: 0);

        await Assert.That(DuplicateSummaryText.Format(report))
            .IsEqualTo("Проверено элементов: 2 · групп дублей: 1 · лишних элементов: 1");
    }
}
