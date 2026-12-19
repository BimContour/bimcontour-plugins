using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Definitions;
using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>Stitching wall axes into closed loops and open chains with the issues of the failed stitches.</summary>
public sealed class ContourChainBuilderTests
{
    [Test]
    public async Task Square_ProducesSingleCounterClockwiseLoop()
    {
        var analysis = ContourChainBuilder.Build(ContourTestData.SquareWalls(4), ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops.Count).IsEqualTo(1);
        await Assert.That(analysis.OpenChains).IsEmpty();
        await Assert.That(analysis.Issues).IsEmpty();
        await Assert.That(analysis.SegmentCount).IsEqualTo(4);
        await Assert.That(analysis.HasClosedLoops).IsTrue();
        await Assert.That(analysis.HasProblems).IsFalse();

        var loop = analysis.ClosedLoops[0];
        await Assert.That(loop.Count).IsEqualTo(4);
        await ContourTestData.AssertLengthAsync(loop.Length, 16, "the perimeter of the 4 x 4 square");
        await Assert.That(loop.SignedArea).IsGreaterThan(0);
        await ContourTestData.AssertLengthAsync(loop.SignedArea, 16, "the area of the 4 x 4 square");
    }

    [Test]
    public async Task ClosedLoop_SegmentsAreContiguous()
    {
        var loop = ContourTestData.SquareLoop(4);

        for (var index = 0; index < loop.Count; index++)
        {
            var current = loop.Segments[index].Curve;
            var next = loop.Segments[(index + 1) % loop.Count].Curve;
            await Assert.That(current.End.DistanceTo(next.Start)).IsLessThan(1e-9);
        }
    }

    [Test]
    public async Task TwoSeparateSquares_ProduceTwoLoops()
    {
        var walls = ContourTestData.SquareWalls(4)
            .Concat(ContourTestData.SquareWalls(4).Select(wall => WithOffset(wall, 10, 0)))
            .ToArray();

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops.Count).IsEqualTo(2);
        await Assert.That(analysis.OpenChains).IsEmpty();
        await Assert.That(analysis.Issues).IsEmpty();
        await Assert.That(analysis.SegmentCount).IsEqualTo(8);
        foreach (var loop in analysis.ClosedLoops)
        {
            await Assert.That(loop.Count).IsEqualTo(4);
            await ContourTestData.AssertLengthAsync(loop.SignedArea, 16, "each square keeps its area");
        }
    }

    [Test]
    public async Task GapLargerThanTolerance_ProducesOpenChainAndIssue()
    {
        var walls = new[]
        {
            ContourTestData.LineWall(1, 0, 0, 4, 0),
            ContourTestData.LineWall(2, 4, 0, 4, 4),
            ContourTestData.LineWall(3, 4, 4, 0.02, 4),
            ContourTestData.LineWall(4, 0, 4, 0, 0)
        };

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops).IsEmpty();
        await Assert.That(analysis.OpenChains.Count).IsEqualTo(1);
        await Assert.That(analysis.HasProblems).IsTrue();

        var chain = analysis.OpenChains[0];
        await Assert.That(chain.Segments.Count).IsEqualTo(4);
        await ContourTestData.AssertLengthAsync(chain.Length, 15.98, "the chain keeps every drawn wall");
        await Assert.That(analysis.Issues.Count).IsEqualTo(1);
        await Assert.That(analysis.Issues[0].Kind).IsEqualTo(ContourIssueKind.OpenChain);
        await Assert.That(analysis.Issues[0].WallId).IsNotNull();
    }

    [Test]
    public async Task BranchAtNode_ProducesBranchIssue()
    {
        var walls = new[]
        {
            ContourTestData.LineWall(1, 0, 0, 4, 0),
            ContourTestData.LineWall(2, 4, 0, 4, 4),
            ContourTestData.LineWall(3, 4, 0, 8, 0)
        };

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops).IsEmpty();
        await Assert.That(analysis.Issues.Any(issue => issue.Kind == ContourIssueKind.Branch)).IsTrue();
        await Assert.That(analysis.Issues.First(issue => issue.Kind == ContourIssueKind.Branch).WallId).IsNotNull();
        await Assert.That(analysis.HasProblems).IsTrue();
    }

    [Test]
    public async Task WallsDrawnInDifferentDirections_AreStitchedIntoCounterClockwiseLoop()
    {
        var walls = new[]
        {
            ContourTestData.LineWall(1, 0, 0, 4, 0),
            ContourTestData.LineWall(2, 4, 4, 4, 0),
            ContourTestData.LineWall(3, 0, 4, 4, 4),
            ContourTestData.LineWall(4, 0, 4, 0, 0)
        };

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops.Count).IsEqualTo(1);
        var loop = analysis.ClosedLoops[0];
        await Assert.That(loop.Count).IsEqualTo(4);
        await Assert.That(loop.SignedArea).IsGreaterThan(0);
        await ContourTestData.AssertLengthAsync(loop.SignedArea, 16, "the area does not depend on the drawn directions");
    }

    [Test]
    public async Task ArcAndLine_CloseTheLoop()
    {
        var walls = new[]
        {
            ContourTestData.LineWall(1, 1, 0, -1, 0),
            ContourTestData.ArcWall(2, 0, 0, 1, -1, 0, 1, 0, true)
        };

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops.Count).IsEqualTo(1);
        var loop = analysis.ClosedLoops[0];
        await Assert.That(loop.Count).IsEqualTo(2);
        await ContourTestData.AssertLengthAsync(loop.Length, 2 + Math.PI, "the diameter plus the semicircle");
        await ContourTestData.AssertLengthAsync(loop.SignedArea, Math.PI / 2, "the area of the half disk");
    }

    [Test]
    public async Task TwoSemicircleArcs_CloseTheFullCircle()
    {
        var walls = new[]
        {
            ContourTestData.ArcWall(1, 0, 0, 1, 1, 0, -1, 0, true),
            ContourTestData.ArcWall(2, 0, 0, 1, -1, 0, 1, 0, true)
        };

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops.Count).IsEqualTo(1);
        var loop = analysis.ClosedLoops[0];
        await Assert.That(loop.Count).IsEqualTo(2);
        await ContourTestData.AssertLengthAsync(loop.Length, 2 * Math.PI, "the circumference of the unit circle");
        await ContourTestData.AssertLengthAsync(loop.SignedArea, Math.PI, "the area of the unit circle");
    }

    [Test]
    public async Task DuplicateWallId_ProducesDuplicateIssueAndIsDropped()
    {
        var walls = ContourTestData.SquareWalls(4)
            .Append(ContourTestData.LineWall(1, 4, 0, 0, 0))
            .ToArray();

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops.Count).IsEqualTo(1);
        await Assert.That(analysis.ClosedLoops[0].Count).IsEqualTo(4);
        await Assert.That(analysis.Issues.Count).IsEqualTo(1);
        await Assert.That(analysis.Issues[0].Kind).IsEqualTo(ContourIssueKind.DuplicateWall);
        await Assert.That(analysis.Issues[0].WallId).IsEqualTo(1L);
    }

    [Test]
    public async Task EndpointsWithinTolerance_AreStitched()
    {
        const double gap = 0.0001;
        var walls = new[]
        {
            ContourTestData.LineWall(1, 0, 0, 4, 0),
            ContourTestData.LineWall(2, 4 + gap, 0, 4 + gap, 4),
            ContourTestData.LineWall(3, 4 + gap, 4 + gap, 0, 4 + gap),
            ContourTestData.LineWall(4, 0, 4 + gap, 0, gap)
        };

        var analysis = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops.Count).IsEqualTo(1);
        await Assert.That(analysis.ClosedLoops[0].Count).IsEqualTo(4);
        await Assert.That(analysis.ClosedLoops[0].SignedArea).IsGreaterThan(15.9);
        await Assert.That(analysis.Issues).IsEmpty();
    }

    [Test]
    public async Task EmptyInput_ReturnsEmptyAnalysis()
    {
        var analysis = ContourChainBuilder.Build(Array.Empty<WallSegmentSource>(), ContourDefaults.EndpointToleranceFeet);

        await Assert.That(analysis.ClosedLoops).IsEmpty();
        await Assert.That(analysis.OpenChains).IsEmpty();
        await Assert.That(analysis.Issues).IsEmpty();
        await Assert.That(analysis.SegmentCount).IsEqualTo(0);
        await Assert.That(analysis.HasClosedLoops).IsFalse();
        await Assert.That(analysis.HasProblems).IsFalse();
    }

    private static WallSegmentSource WithOffset(WallSegmentSource wall, double deltaX, double deltaY)
    {
        var curve = wall.Curve;
        var start = new PlanPoint(curve.Start.X + deltaX, curve.Start.Y + deltaY);
        var end = new PlanPoint(curve.End.X + deltaX, curve.End.Y + deltaY);
        return new WallSegmentSource(wall.WallId + 10, new PlanLine(start, end), wall.Thickness, wall.LevelId);
    }
}
