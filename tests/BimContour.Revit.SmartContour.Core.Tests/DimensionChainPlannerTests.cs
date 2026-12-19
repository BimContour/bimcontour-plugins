using BimContour.Revit.SmartContour.Core.Dimensions;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The dimension chain planner: direction breaks, jog absorption, limit breaks and axis anchors.</summary>
public sealed class DimensionChainPlannerTests
{
    private static readonly double OffsetFeet = SmartContourUnits.MillimetersToFeet(1000.0);

    [Test]
    public async Task Rectangle_ProducesOneChainPerSide()
    {
        var plans = DimensionChainPlanner.Build(RectangleSides(), Array.Empty<PlanSegment>(), new DimensionChainOptions());

        await Assert.That(plans.Count).IsEqualTo(4);
        await Assert.That(plans[0].Points.Count).IsEqualTo(2);
        await Assert.That(plans[0].SideIndices.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Rectangle_LinesAreOffsetOutward()
    {
        var plans = DimensionChainPlanner.Build(RectangleSides(), Array.Empty<PlanSegment>(), new DimensionChainOptions());

        var left = plans[0];
        await Assert.That(Math.Abs(left.LineStart.X + OffsetFeet)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(left.LineEnd.X + OffsetFeet)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(left.LineStart.Y - 0.0)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(left.LineEnd.Y - 10.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task ShortJog_IsAbsorbedIntoTheChain()
    {
        var sides = new[]
        {
            Segment(0, 0, 10, 0),
            Segment(10, 0, 10, 1),
            Segment(10, 1, 15, 1)
        };

        var plans = DimensionChainPlanner.Build(sides, Array.Empty<PlanSegment>(), new DimensionChainOptions());

        await Assert.That(plans.Count).IsEqualTo(1);
        await Assert.That(plans[0].SideIndices.Count).IsEqualTo(2);
        await Assert.That(plans[0].Points.Count).IsEqualTo(3);
        await Assert.That(Math.Abs(plans[0].LineStart.X - 0.0)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(plans[0].LineEnd.X - 15.0)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(plans[0].LineStart.Y - (1.0 + OffsetFeet))).IsLessThan(1e-6);
    }

    [Test]
    public async Task LongJog_BreaksTheChain()
    {
        var sides = new[]
        {
            Segment(0, 0, 10, 0),
            Segment(10, 0, 10, 10),
            Segment(10, 10, 15, 10)
        };

        var plans = DimensionChainPlanner.Build(sides, Array.Empty<PlanSegment>(), new DimensionChainOptions());

        await Assert.That(plans.Count).IsEqualTo(3);
        await Assert.That(plans[0].SideIndices.Count).IsEqualTo(1);
        await Assert.That(plans[1].SideIndices.Count).IsEqualTo(2);
        await Assert.That(plans[2].SideIndices.Count).IsEqualTo(2);
    }

    [Test]
    public async Task AxisOutside_ExtendsTheLine()
    {
        var axes = new[]
        {
            Segment(-20, -5, 20, -5),
            Segment(-20, 5, 20, 5),
            Segment(-20, 10, 20, 10)
        };

        var plans = DimensionChainPlanner.Build(RectangleSides(), axes, new DimensionChainOptions());

        await Assert.That(Math.Abs(plans[0].LineStart.Y + 5.0)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(plans[0].LineEnd.Y - 10.0)).IsLessThan(1e-6);
        await Assert.That(plans[0].Points.Count).IsEqualTo(4);
    }

    [Test]
    public async Task AxisInside_AddsTickWithoutMovingEnds()
    {
        var axes = new[]
        {
            Segment(-20, 5, 20, 5)
        };

        var plans = DimensionChainPlanner.Build(RectangleSides(), axes, new DimensionChainOptions());

        await Assert.That(Math.Abs(plans[0].LineStart.Y - 0.0)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(plans[0].LineEnd.Y - 10.0)).IsLessThan(1e-6);
        await Assert.That(plans[0].Points.Count).IsEqualTo(3);
    }

    [Test]
    public async Task AxisAnchors_CanBeDisabled()
    {
        var axes = new[] { Segment(-20, -5, 20, -5) };
        var options = new DimensionChainOptions { UseAxisAnchors = false };

        var plans = DimensionChainPlanner.Build(RectangleSides(), axes, options);

        await Assert.That(plans[0].Points.Count).IsEqualTo(2);
    }

    [Test]
    public async Task OneChainPerFacade_IgnoresTheLengthLimit()
    {
        var sides = new[]
        {
            Segment(0, 0, 8, 0),
            Segment(8, 0, 16, 0),
            Segment(16, 0, 24, 0)
        };
        var options = new DimensionChainOptions { OneChainPerFacade = true, ChainMaxLengthMillimeters = 1000.0 };

        var plans = DimensionChainPlanner.Build(sides, Array.Empty<PlanSegment>(), options);

        await Assert.That(plans.Count).IsEqualTo(1);
        await Assert.That(plans[0].Points.Count).IsEqualTo(4);
    }

    [Test]
    public async Task LengthLimit_BreaksAtSideBoundary()
    {
        var sides = new[]
        {
            Segment(0, 0, 8, 0),
            Segment(8, 0, 16, 0),
            Segment(16, 0, 24, 0)
        };
        var options = new DimensionChainOptions
        {
            OneChainPerFacade = false,
            ChainMaxLengthMillimeters = 10.0 * SmartContourUnits.MillimetersPerFoot
        };

        var plans = DimensionChainPlanner.Build(sides, Array.Empty<PlanSegment>(), options);

        await Assert.That(plans.Count).IsEqualTo(2);
        await Assert.That(plans[0].SideIndices.Count).IsEqualTo(2);
        await Assert.That(plans[1].SideIndices.Count).IsEqualTo(2);
    }

    [Test]
    public async Task EmptyInput_ReturnsEmpty()
    {
        var plans = DimensionChainPlanner.Build(Array.Empty<PlanSegment>(), Array.Empty<PlanSegment>(), new DimensionChainOptions());

        await Assert.That(plans.Count).IsEqualTo(0);
    }

    [Test]
    public async Task UnionRectangle_PlansOneChainPerFacade()
    {
        var union = BimContour.Revit.SmartContour.Core.Union.PlanUnionOutlineBuilder.Build(
        [
            new BimContour.Revit.SmartContour.Core.Geometry.PlanPolygon(
                1,
                [
                    new PlanPoint(0, 0),
                    new PlanPoint(0, 10),
                    new PlanPoint(10, 10),
                    new PlanPoint(10, 0)
                ])
        ]);
        var walk = union.Walks[0];
        var sides = new List<PlanSegment>();
        foreach (var group in walk.Groups)
        {
            foreach (var side in group.Sides) sides.Add(new PlanSegment(side.Start, side.End));
        }

        var plans = DimensionChainPlanner.Build(sides, Array.Empty<PlanSegment>(), new DimensionChainOptions());

        await Assert.That(plans.Count).IsEqualTo(4);
    }

    private static List<PlanSegment> RectangleSides() =>
    [
        Segment(0, 0, 0, 10),
        Segment(0, 10, 10, 10),
        Segment(10, 10, 10, 0),
        Segment(10, 0, 0, 0)
    ];

    private static PlanSegment Segment(double startX, double startY, double endX, double endY) =>
        new(new PlanPoint(startX, startY), new PlanPoint(endX, endY));
}
