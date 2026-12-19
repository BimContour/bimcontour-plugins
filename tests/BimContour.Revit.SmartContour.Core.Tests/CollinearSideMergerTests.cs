using BimContour.Revit.SmartContour.Core.Contours;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The collinear merger: walk-order merging with cyclic closure and inner-edge chains.</summary>
public sealed class CollinearSideMergerTests
{
    [Test]
    public async Task InOrder_SplitsBottomRunIntoOneGroup()
    {
        var sides = new List<ContourSide>
        {
            new(1, 0, 0, new PlanPoint(0, 0), new PlanPoint(4, 0)),
            new(1, 1, 1, new PlanPoint(4, 0), new PlanPoint(10, 0)),
            new(1, 2, 0, new PlanPoint(10, 0), new PlanPoint(10, 10)),
            new(1, 3, 0, new PlanPoint(10, 10), new PlanPoint(0, 10)),
            new(1, 4, 0, new PlanPoint(0, 10), new PlanPoint(0, 0))
        };

        var groups = CollinearSideMerger.MergeAdjacentInOrder(sides, 0.5, 1e-3, ContourGroupKind.Perimeter, 0);

        await Assert.That(groups.Count).IsEqualTo(4);
        await Assert.That(groups[0].Start.Equals(new PlanPoint(0, 0))).IsTrue();
        await Assert.That(groups[0].End.Equals(new PlanPoint(10, 0))).IsTrue();
        await Assert.That(groups[0].Sides.Count).IsEqualTo(2);
    }

    [Test]
    public async Task CyclicClosure_MergesRunSplitAtStartVertex()
    {
        var sides = new List<ContourSide>
        {
            new(1, 0, 0, new PlanPoint(5, 10), new PlanPoint(10, 10)),
            new(1, 1, 0, new PlanPoint(10, 10), new PlanPoint(10, 0)),
            new(1, 2, 0, new PlanPoint(10, 0), new PlanPoint(0, 0)),
            new(1, 3, 0, new PlanPoint(0, 0), new PlanPoint(0, 10)),
            new(1, 4, 0, new PlanPoint(0, 10), new PlanPoint(5, 10))
        };

        var groups = CollinearSideMerger.MergeAdjacentInOrder(sides, 0.5, 1e-3, ContourGroupKind.Perimeter, 0);

        await Assert.That(groups.Count).IsEqualTo(4);
        await Assert.That(groups[0].Start.Equals(new PlanPoint(0, 10))).IsTrue();
        await Assert.That(groups[0].End.Equals(new PlanPoint(10, 10))).IsTrue();
        await Assert.That(groups[0].Sides.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Chains_MergeReversedInnerSides()
    {
        var sides = new List<ContourSide>
        {
            new(1, 0, 0, new PlanPoint(10, 0), new PlanPoint(5, 0)),
            new(1, 1, 0, new PlanPoint(0, 0), new PlanPoint(5, 0))
        };

        var groups = CollinearSideMerger.MergeChains(sides, 0.5, 1e-3, 1e-3, ContourGroupKind.InnerEdge);

        await Assert.That(groups.Count).IsEqualTo(1);
        await Assert.That(groups[0].Start.Equals(new PlanPoint(10, 0))).IsTrue();
        await Assert.That(groups[0].End.Equals(new PlanPoint(0, 0))).IsTrue();
        await Assert.That(groups[0].Sides.Count).IsEqualTo(2);
        await Assert.That(groups[0].Sides[1].Reversed).IsTrue();
    }

    [Test]
    public async Task Chains_GapBeyondTolerance_StaysTwoGroups()
    {
        var sides = new List<ContourSide>
        {
            new(1, 0, 0, new PlanPoint(0, 0), new PlanPoint(5, 0)),
            new(1, 1, 0, new PlanPoint(5.002, 0), new PlanPoint(10, 0))
        };

        var groups = CollinearSideMerger.MergeChains(sides, 0.5, 1e-3, 0.001, ContourGroupKind.InnerEdge);

        await Assert.That(groups.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Chains_GapWithinTolerance_BecomesOneGroup()
    {
        var sides = new List<ContourSide>
        {
            new(1, 0, 0, new PlanPoint(0, 0), new PlanPoint(5, 0)),
            new(1, 1, 0, new PlanPoint(5.002, 0), new PlanPoint(10, 0))
        };

        var groups = CollinearSideMerger.MergeChains(sides, 0.5, 1e-3, 0.01, ContourGroupKind.InnerEdge);

        await Assert.That(groups.Count).IsEqualTo(1);
    }
}
