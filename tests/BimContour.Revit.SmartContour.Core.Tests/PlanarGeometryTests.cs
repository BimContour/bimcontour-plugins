using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The planar primitives: intersections, area, point containment and splitting.</summary>
public sealed class PlanarGeometryTests
{
    [Test]
    public async Task ProperCrossing_ReturnsHalfParameters()
    {
        var intersection = PlanarGeometry.ComputeIntersection(
            new PlanPoint(0, 0),
            new PlanPoint(10, 10),
            new PlanPoint(0, 10),
            new PlanPoint(10, 0),
            1e-6);

        await Assert.That(intersection.Kind).IsEqualTo(SegmentIntersectionKind.Proper);
        await Assert.That(Math.Abs(intersection.Ta - 0.5)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(intersection.Tb - 0.5)).IsLessThan(1e-9);
    }

    [Test]
    public async Task EndpointOnInterior_ReturnsEndpointTouch()
    {
        var intersection = PlanarGeometry.ComputeIntersection(
            new PlanPoint(0, 0),
            new PlanPoint(10, 0),
            new PlanPoint(5, 0),
            new PlanPoint(5, 10),
            1e-6);

        await Assert.That(intersection.Kind).IsEqualTo(SegmentIntersectionKind.EndpointTouch);
        await Assert.That(Math.Abs(intersection.Ta - 0.5)).IsLessThan(1e-9);
        await Assert.That(intersection.Tb).IsEqualTo(0.0);
    }

    [Test]
    public async Task CollinearOverlap_ReturnsBothIntervals()
    {
        var intersection = PlanarGeometry.ComputeIntersection(
            new PlanPoint(0, 0),
            new PlanPoint(10, 0),
            new PlanPoint(5, 0),
            new PlanPoint(15, 0),
            1e-6);

        await Assert.That(intersection.Kind).IsEqualTo(SegmentIntersectionKind.CollinearOverlap);
        await Assert.That(Math.Abs(intersection.OverlapTa0 - 0.5)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(intersection.OverlapTa1 - 1.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(intersection.OverlapTb0 - 0.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(intersection.OverlapTb1 - 0.5)).IsLessThan(1e-9);
    }

    [Test]
    public async Task SharedVertex_NeedsNoSplit()
    {
        var intersection = PlanarGeometry.ComputeIntersection(
            new PlanPoint(0, 0),
            new PlanPoint(10, 0),
            new PlanPoint(10, 0),
            new PlanPoint(10, 10),
            1e-6);

        await Assert.That(intersection.Kind).IsEqualTo(SegmentIntersectionKind.None);
    }

    [Test]
    public async Task ParallelApart_NeedsNoSplit()
    {
        var intersection = PlanarGeometry.ComputeIntersection(
            new PlanPoint(0, 0),
            new PlanPoint(10, 0),
            new PlanPoint(0, 5),
            new PlanPoint(10, 5),
            1e-6);

        await Assert.That(intersection.Kind).IsEqualTo(SegmentIntersectionKind.None);
    }

    [Test]
    public async Task SignedArea_PositiveCounterClockwise_NegativeClockwise()
    {
        var counterClockwise = Square();
        var clockwise = counterClockwise.Reverse().ToArray();

        await Assert.That(PlanarGeometry.SignedArea(counterClockwise)).IsEqualTo(100.0);
        await Assert.That(PlanarGeometry.SignedArea(clockwise)).IsEqualTo(-100.0);
    }

    [Test]
    public async Task PointInPolygon_InsideAndOutside()
    {
        var square = Square();

        await Assert.That(PlanarGeometry.IsPointInPolygon(new PlanPoint(5, 5), square)).IsTrue();
        await Assert.That(PlanarGeometry.IsPointInPolygon(new PlanPoint(15, 5), square)).IsFalse();
    }

    [Test]
    public async Task SplitByParams_ProducesThreeParts()
    {
        var parts = PlanarGeometry.SplitByParams(
            new PlanPoint(0, 0),
            new PlanPoint(10, 0),
            new[] { 0.2, 0.5 });

        await Assert.That(parts.Count).IsEqualTo(3);
        await Assert.That(Math.Abs(parts[0].Start.DistanceTo(parts[0].End) - 2.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(parts[1].Start.DistanceTo(parts[1].End) - 3.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(parts[2].Start.DistanceTo(parts[2].End) - 5.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task DistanceToSegment_IsPerpendicularForInteriorProjection()
    {
        var distance = PlanarGeometry.DistanceToSegment(
            new PlanPoint(5, 5),
            new PlanPoint(0, 0),
            new PlanPoint(10, 0));

        await Assert.That(Math.Abs(distance - 5.0)).IsLessThan(1e-9);
    }

    private static PlanPoint[] Square() =>
    [
        new(0, 0),
        new(10, 0),
        new(10, 10),
        new(0, 10)
    ];
}
