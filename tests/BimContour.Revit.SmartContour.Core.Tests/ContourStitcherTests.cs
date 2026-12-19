using BimContour.Revit.SmartContour.Core.Contours;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The contour stitcher: closed walks, clockwise orientation, start vertex and gaps.</summary>
public sealed class ContourStitcherTests
{
    [Test]
    public async Task Square_Closes_RunsClockwise_StartsAtMinXAmongMaxY()
    {
        var walks = ContourStitcher.BuildClosedWalks(SquareSides(0.0), 1e-6, out var unclosed);

        await Assert.That(unclosed).IsEqualTo(0);
        await Assert.That(walks.Count).IsEqualTo(1);
        await Assert.That(walks[0].IsClockwise).IsTrue();
        await Assert.That(walks[0].Vertices[0].Equals(new PlanPoint(0, 10))).IsTrue();
    }

    [Test]
    public async Task GapWithinTolerance_ClosesTheWalk()
    {
        var walks = ContourStitcher.BuildClosedWalks(SquareSides(0.005), 0.01, out var unclosed);

        await Assert.That(unclosed).IsEqualTo(0);
        await Assert.That(walks.Count).IsEqualTo(1);
    }

    [Test]
    public async Task GapBeyondTolerance_LeavesTheChainUnclosed()
    {
        var walks = ContourStitcher.BuildClosedWalks(SquareSides(0.005), 0.001, out var unclosed);

        await Assert.That(walks.Count).IsEqualTo(0);
        await Assert.That(unclosed).IsEqualTo(4);
    }

    [Test]
    public async Task TwoDisjointSquares_ProduceTwoWalks()
    {
        var sides = new List<ContourSide>();
        sides.AddRange(SquareSides(0.0));
        sides.AddRange(SquareSides(0.0, 100.0));
        var walks = ContourStitcher.BuildClosedWalks(sides, 1e-6, out var unclosed);

        await Assert.That(unclosed).IsEqualTo(0);
        await Assert.That(walks.Count).IsEqualTo(2);
    }

    [Test]
    public async Task OpenChain_ProducesNoWalk()
    {
        var sides = new List<ContourSide>
        {
            new(1, 0, 0, new PlanPoint(0, 0), new PlanPoint(10, 0)),
            new(1, 1, 0, new PlanPoint(10, 0), new PlanPoint(10, 10)),
            new(1, 2, 0, new PlanPoint(10, 10), new PlanPoint(0, 10))
        };

        var walks = ContourStitcher.BuildClosedWalks(sides, 1e-6, out var unclosed);

        await Assert.That(walks.Count).IsEqualTo(0);
        await Assert.That(unclosed).IsEqualTo(3);
    }

    private static List<ContourSide> SquareSides(double closingGap, double offsetX = 0.0) =>
    [
        new(1, 0, 0, new PlanPoint(offsetX, 0), new PlanPoint(offsetX + 10, 0)),
        new(1, 1, 0, new PlanPoint(offsetX + 10, 0), new PlanPoint(offsetX + 10, 10)),
        new(1, 2, 0, new PlanPoint(offsetX + 10, 10), new PlanPoint(offsetX, 10)),
        new(1, 3, 0, new PlanPoint(offsetX, 10), new PlanPoint(offsetX, closingGap))
    ];
}
