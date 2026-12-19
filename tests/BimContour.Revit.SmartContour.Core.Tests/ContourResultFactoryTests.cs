using BimContour.Revit.SmartContour.Core.Crop;
using BimContour.Revit.SmartContour.Core.Geometry;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.SmartContour.Core.Union;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The result factory: rows, labels and summaries of both tools.</summary>
public sealed class ContourResultFactoryTests
{
    [Test]
    public async Task CropSquare_ProducesFourRowsAndSummary()
    {
        var contour = new RectilinearContourResult(
            [
                new PlanPoint(0, 0),
                new PlanPoint(10, 0),
                new PlanPoint(10, 10),
                new PlanPoint(0, 10)
            ],
            false);

        var result = ContourResultFactory.ForCrop(contour, elementCount: 5, roomCount: 2);

        await Assert.That(result.Mode).IsEqualTo(ContourMode.ViewCrop);
        await Assert.That(result.Rows.Count).IsEqualTo(4);
        await Assert.That(result.HasProblems).IsFalse();
        await Assert.That(result.Summary.Contains("Обрезка вида")).IsTrue();
        await Assert.That(Math.Abs(result.AreaSquareMeters - 9.290304)).IsLessThan(1e-6);
        await Assert.That(result.Rows[0].KindLabel).IsEqualTo("Периметр");
    }

    [Test]
    public async Task EmptyCrop_IsAProblemWithReason()
    {
        var result = ContourResultFactory.ForCrop(RectilinearContourResult.Empty, 0, 0);

        await Assert.That(result.HasProblems).IsTrue();
        await Assert.That(result.Rows.Count).IsEqualTo(0);
        await Assert.That(result.Summary.Contains("не построен")).IsTrue();
    }

    [Test]
    public async Task UnionRectangle_ProducesFourRowsAndSummary()
    {
        var union = PlanUnionOutlineBuilder.Build(
        [
            new PlanPolygon(
                1,
                [
                    new PlanPoint(0, 0),
                    new PlanPoint(10, 0),
                    new PlanPoint(10, 10),
                    new PlanPoint(0, 10)
                ])
        ]);

        var result = ContourResultFactory.ForUnion(union, floorCount: 1, includeInnerEdges: true);

        await Assert.That(result.Mode).IsEqualTo(ContourMode.FloorUnion);
        await Assert.That(result.Rows.Count).IsEqualTo(4);
        await Assert.That(result.HasProblems).IsFalse();
        await Assert.That(result.Summary.Contains("Контур перекрытий")).IsTrue();
        await Assert.That(result.Rows[0].OwnerText).IsEqualTo("1");
    }

    [Test]
    public async Task EmptyUnion_IsAProblemWithReason()
    {
        var result = ContourResultFactory.ForUnion(PlanUnionResult.Empty, floorCount: 0, includeInnerEdges: false);

        await Assert.That(result.HasProblems).IsTrue();
        await Assert.That(result.Summary.Contains("не построен")).IsTrue();
    }

    [Test]
    public async Task OwnerText_ListsDistinctIds_AndCapsLongLists()
    {
        var shortText = ContourText.OwnerText([3, 1, 3]);
        var longText = ContourText.OwnerText(Enumerable.Range(1, 12).Select(value => (long)value));

        await Assert.That(shortText).IsEqualTo("1, 3");
        await Assert.That(longText.EndsWith("…", StringComparison.Ordinal)).IsTrue();
        await Assert.That(longText.StartsWith("1, 2, 3", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task FormatPoint_UsesMillimetres()
    {
        var text = ContourText.FormatPoint(new PlanPoint(1.0, 2.0));

        await Assert.That(text).IsEqualTo("304.8; 609.6");
    }
}
