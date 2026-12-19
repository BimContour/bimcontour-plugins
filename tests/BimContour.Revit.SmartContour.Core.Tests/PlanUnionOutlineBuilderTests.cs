using BimContour.Revit.SmartContour.Core.Geometry;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.SmartContour.Core.Union;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The floor union outline: arrangement, coverage classification, deduplication and walks.</summary>
public sealed class PlanUnionOutlineBuilderTests
{
    [Test]
    public async Task SingleRectangle_ProducesFourPerimeterLines()
    {
        var result = PlanUnionOutlineBuilder.Build([Rectangle(1, 0, 0, 10, 10)]);

        await Assert.That(result.HasContour).IsTrue();
        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(4);
        await Assert.That(result.HoleGroups.Count).IsEqualTo(0);
        await Assert.That(result.InnerGroups.Count).IsEqualTo(0);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 100.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task TwoAdjacentRectangles_ShareAnInnerEdge()
    {
        var result = PlanUnionOutlineBuilder.Build(
        [
            Rectangle(1, 0, 0, 10, 10),
            Rectangle(2, 10, 0, 20, 10)
        ]);

        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(4);
        await Assert.That(result.InnerGroups.Count).IsGreaterThanOrEqualTo(1);
        await Assert.That(result.DuplicatesDropped).IsGreaterThanOrEqualTo(1);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 200.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task LShape_ProducesSixPerimeterLines()
    {
        var result = PlanUnionOutlineBuilder.Build(
        [
            Rectangle(1, 0, 0, 10, 10),
            Rectangle(2, 10, 0, 20, 5)
        ]);

        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(6);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 150.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task OverlappingRectangles_UnionBecomesOneRectangle()
    {
        var result = PlanUnionOutlineBuilder.Build(
        [
            Rectangle(1, 0, 0, 10, 10),
            Rectangle(2, 5, 0, 15, 10)
        ]);

        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(4);
        await Assert.That(result.InnerGroups.Count).IsGreaterThanOrEqualTo(2);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 150.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task RectangleWithOpening_ProducesPerimeterAndHoleLines()
    {
        var result = PlanUnionOutlineBuilder.Build(
        [
            new PlanPolygon(
                1,
                Square(0, 0, 100, 100),
                [Square(40, 40, 60, 60)])
        ]);

        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(4);
        await Assert.That(result.HoleGroups.Count).IsEqualTo(4);
        await Assert.That(result.Walks.Count).IsEqualTo(2);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 9600.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task OpeningIgnored_WhenHolesAreDisabled()
    {
        var options = new UnionContourOptions { IncludeHoles = false };
        var result = PlanUnionOutlineBuilder.Build(
        [
            new PlanPolygon(
                1,
                Square(0, 0, 100, 100),
                [Square(40, 40, 60, 60)])
        ], options);

        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(4);
        await Assert.That(result.HoleGroups.Count).IsEqualTo(0);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 10000.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task TwoDisjointRectangles_ProduceTwoOuterWalks()
    {
        var result = PlanUnionOutlineBuilder.Build(
        [
            Rectangle(1, 0, 0, 10, 10),
            Rectangle(2, 100, 0, 110, 10)
        ]);

        await Assert.That(result.Walks.Count).IsEqualTo(2);
        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(8);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 200.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task CoincidentRectangles_AreDeduplicated()
    {
        var result = PlanUnionOutlineBuilder.Build(
        [
            Rectangle(1, 0, 0, 10, 10),
            Rectangle(2, 0, 0, 10, 10)
        ]);

        await Assert.That(result.PerimeterGroups.Count).IsEqualTo(4);
        await Assert.That(result.DuplicatesDropped).IsEqualTo(4);
        await Assert.That(Math.Abs(result.AreaSquareFeet - 100.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task EmptyInput_ReturnsEmpty()
    {
        var result = PlanUnionOutlineBuilder.Build(Array.Empty<PlanPolygon>());

        await Assert.That(result.HasContour).IsFalse();
        await Assert.That(result.Walks.Count).IsEqualTo(0);
    }

    private static PlanPolygon Rectangle(long ownerId, double minX, double minY, double maxX, double maxY) =>
        new(ownerId, Square(minX, minY, maxX, maxY));

    private static PlanPoint[] Square(double minX, double minY, double maxX, double maxY) =>
    [
        new(minX, minY),
        new(maxX, minY),
        new(maxX, maxY),
        new(minX, maxY)
    ];
}
