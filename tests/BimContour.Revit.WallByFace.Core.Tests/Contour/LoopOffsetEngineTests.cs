using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Definitions;
using BimContour.Revit.WallByFace.Core.Geometry;
using BimContour.Revit.WallByFace.Core.Offsetting;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>The offset loop engine: trimming the joints, the offset modes and the failure report.</summary>
public sealed class LoopOffsetEngineTests
{
    private const double SquareSize = 4.0;

    private const double WallThickness = 0.5;

    [Test]
    public async Task CenterlineInside_TrimsTheSquareCorners()
    {
        var loop = ContourTestData.SquareLoop(SquareSize, WallThickness);
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 0.5, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsTrue();
        await Assert.That(result.Loop).IsNotNull();
        var offset = result.Loop!;
        await Assert.That(offset.Segments.Count).IsEqualTo(4);
        await ContourTestData.AssertCornersAsync(
            ContourTestData.OffsetSegmentStarts(offset),
            (0.5, 0.5),
            (3.5, 0.5),
            (3.5, 3.5),
            (0.5, 3.5));
        await ContourTestData.AssertLengthAsync(offset.Length, 12, "the perimeter of the 3 x 3 offset square");
    }

    [Test]
    public async Task CenterlineOutside_GrowsTheSquare()
    {
        var loop = ContourTestData.SquareLoop(SquareSize, WallThickness);
        var request = new OffsetRequest(OffsetDirection.Outside, OffsetMode.Centerline, 0.5, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsTrue();
        var offset = result.Loop!;
        await ContourTestData.AssertCornersAsync(
            ContourTestData.OffsetSegmentStarts(offset),
            (-0.5, -0.5),
            (4.5, -0.5),
            (4.5, 4.5),
            (-0.5, 4.5));
        await ContourTestData.AssertLengthAsync(offset.Length, 20, "the perimeter of the 5 x 5 offset square");
    }

    [Test]
    public async Task FlushInside_OffsetsByHalfOfBothThicknesses()
    {
        var loop = ContourTestData.SquareLoop(SquareSize, 1.0);
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Flush, 100, 0.5);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(request.SignedDistanceFor(1.0)).IsEqualTo(0.75);
        await Assert.That(result.IsSuccess).IsTrue();
        var offset = result.Loop!;
        await ContourTestData.AssertCornersAsync(
            ContourTestData.OffsetSegmentStarts(offset),
            (0.75, 0.75),
            (3.25, 0.75),
            (3.25, 3.25),
            (0.75, 3.25));
        await ContourTestData.AssertLengthAsync(offset.Length, 10, "the perimeter of the 2.5 x 2.5 offset square");
    }

    [Test]
    public async Task CollinearSideSplitInTwo_KeepsTheSmoothJoint()
    {
        var walls = new[]
        {
            ContourTestData.LineWall(1, 0, 0, 2, 0),
            ContourTestData.LineWall(2, 2, 0, 4, 0),
            ContourTestData.LineWall(3, 4, 0, 4, 4),
            ContourTestData.LineWall(4, 4, 4, 0, 4),
            ContourTestData.LineWall(5, 0, 4, 0, 0)
        };
        var loop = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet).ClosedLoops[0];
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 0.5, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsTrue();
        var offset = result.Loop!;
        await Assert.That(offset.Segments.Count).IsEqualTo(5);
        await ContourTestData.AssertLengthAsync(offset.Length, 12, "the split bottom side is not shortened at the smooth joint");

        var secondBottom = offset.Segments.First(segment => segment.Source.Source.WallId == 2);
        await ContourTestData.AssertPointAsync(secondBottom.Curve.Start, 2, 0.5, "the smooth joint keeps the wall end image");
        await ContourTestData.AssertPointAsync(secondBottom.Curve.End, 3.5, 0.5, "the corner trims the split side");
    }

    [Test]
    public async Task RoundedRectangle_OffsetsLinesAndArcRadii()
    {
        var loop = RoundedRectangleLoop(10, 6, 2);
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 1, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsTrue();
        var offset = result.Loop!;
        await Assert.That(offset.Segments.Count).IsEqualTo(8);
        await ContourTestData.AssertLengthAsync(offset.Length, 16 + 2 * Math.PI, "the four straight sides plus the four radius 1 quarter arcs");

        var arcs = offset.Segments.Select(segment => segment.Curve).OfType<PlanArc>().ToArray();
        await Assert.That(arcs.Length).IsEqualTo(4);
        foreach (var arc in arcs)
        {
            await ContourTestData.AssertLengthAsync(arc.Radius, 1, "every corner arc loses one foot of radius");
            await Assert.That(arc.IsCounterClockwise).IsTrue();
        }

        var arcCenters = arcs.Select(arc => arc.Center).ToArray();
        await ContourTestData.AssertCornersAsync(
            arcCenters,
            (8, 2),
            (8, 4),
            (2, 4),
            (2, 2));

        var lineEnds = offset.Segments
            .Select(segment => segment.Curve)
            .OfType<PlanLine>()
            .SelectMany(line => new[] { line.Start, line.End })
            .ToArray();
        await ContourTestData.AssertCornersAsync(
            lineEnds,
            (2, 1),
            (8, 1),
            (9, 2),
            (9, 4),
            (8, 5),
            (2, 5),
            (1, 4),
            (1, 2));
    }

    [Test]
    public async Task TwoArcCircle_OffsetInside_ShrinksBothSemicircles()
    {
        var walls = new[]
        {
            ContourTestData.ArcWall(1, 0, 0, 1, 1, 0, -1, 0, true),
            ContourTestData.ArcWall(2, 0, 0, 1, -1, 0, 1, 0, true)
        };
        var loop = ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet).ClosedLoops[0];
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 0.25, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsTrue();
        var offset = result.Loop!;
        await Assert.That(offset.Segments.Count).IsEqualTo(2);
        foreach (var arc in offset.Segments.Select(segment => segment.Curve).OfType<PlanArc>())
        {
            await ContourTestData.AssertLengthAsync(arc.Radius, 0.75, "the circle shrinks by the offset distance");
        }

        await ContourTestData.AssertLengthAsync(offset.Length, 2 * Math.PI * 0.75, "the shrunk circumference");
    }

    [Test]
    public async Task TooLargeInwardOffset_ReturnsFailure()
    {
        var loop = ContourTestData.SquareLoop(SquareSize, WallThickness);
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 3, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Loop).IsNull();
        await Assert.That(result.FailureMessage).IsNotNull();
        await Assert.That(string.IsNullOrWhiteSpace(result.FailureMessage)).IsFalse();
    }

    [Test]
    public async Task ArcRadiusSmallerThanOffset_ReturnsFailureWithWallId()
    {
        var loop = RoundedRectangleLoop(10, 6, 2);
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 2.5, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.FailureMessage).IsNotNull();
        await Assert.That(result.FailureWallId).IsNotNull();
    }

    [Test]
    public async Task SelfIntersectingOffset_ReturnsFailure()
    {
        var loop = NotchedBarLoop();
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 0.7, WallThickness);

        var result = LoopOffsetEngine.Offset(loop, request);

        await Assert.That(result.IsSuccess).IsFalse();
        await Assert.That(result.Loop).IsNull();
        await Assert.That(result.FailureMessage).IsNotNull();
        await Assert.That(string.IsNullOrWhiteSpace(result.FailureMessage)).IsFalse();
    }

    [Test]
    public async Task OffsetLoopResult_KeepsTheSuccessAndFailureState()
    {
        var loop = ContourTestData.SquareLoop(SquareSize, WallThickness);
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 0.5, WallThickness);
        var offsetLoop = LoopOffsetEngine.Offset(loop, request).Loop!;

        var success = OffsetLoopResult.Success(offsetLoop);
        var failure = OffsetLoopResult.Failure("Смещение слишком велико", 42);

        await Assert.That(success.IsSuccess).IsTrue();
        await Assert.That(success.Loop).IsNotNull();
        await Assert.That(success.FailureMessage).IsNull();
        await Assert.That(success.FailureWallId).IsNull();
        await Assert.That(failure.IsSuccess).IsFalse();
        await Assert.That(failure.Loop).IsNull();
        await Assert.That(failure.FailureMessage).IsEqualTo("Смещение слишком велико");
        await Assert.That(failure.FailureWallId).IsEqualTo(42L);
    }

    private static ContourLoop RoundedRectangleLoop(double width, double height, double radius)
    {
        var walls = new[]
        {
            ContourTestData.LineWall(1, radius, 0, width - radius, 0),
            ContourTestData.ArcWall(2, width - radius, radius, radius, width - radius, 0, width, radius, true),
            ContourTestData.LineWall(3, width, radius, width, height - radius),
            ContourTestData.ArcWall(4, width - radius, height - radius, radius, width, height - radius, width - radius, height, true),
            ContourTestData.LineWall(5, width - radius, height, radius, height),
            ContourTestData.ArcWall(6, radius, height - radius, radius, radius, height, 0, height - radius, true),
            ContourTestData.LineWall(7, 0, height - radius, 0, radius),
            ContourTestData.ArcWall(8, radius, radius, radius, 0, radius, radius, 0, true)
        };
        return ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet).ClosedLoops[0];
    }

    private static ContourLoop NotchedBarLoop()
    {
        var walls = new[]
        {
            ContourTestData.LineWall(1, 0, 0, 10, 0),
            ContourTestData.LineWall(2, 10, 0, 10, 2),
            ContourTestData.LineWall(3, 10, 2, 6, 2),
            ContourTestData.LineWall(4, 6, 2, 6, 1),
            ContourTestData.LineWall(5, 6, 1, 4, 1),
            ContourTestData.LineWall(6, 4, 1, 4, 2),
            ContourTestData.LineWall(7, 4, 2, 0, 2),
            ContourTestData.LineWall(8, 0, 2, 0, 0)
        };
        return ContourChainBuilder.Build(walls, ContourDefaults.EndpointToleranceFeet).ClosedLoops[0];
    }
}
