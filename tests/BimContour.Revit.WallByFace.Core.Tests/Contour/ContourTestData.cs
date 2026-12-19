using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Definitions;
using BimContour.Revit.WallByFace.Core.Geometry;
using BimContour.Revit.WallByFace.Core.Offsetting;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>Shared contour geometry of the tests: wall builders, loops and the tolerance assertions.</summary>
internal static class ContourTestData
{
    internal const double Tolerance = 1e-6;

    internal const double DefaultThicknessFeet = 0.5;

    internal static WallSegmentSource LineWall(
        long wallId,
        double startX,
        double startY,
        double endX,
        double endY,
        double thickness = DefaultThicknessFeet,
        long levelId = 1) =>
        new(wallId, new PlanLine(new PlanPoint(startX, startY), new PlanPoint(endX, endY)), thickness, levelId);

    internal static WallSegmentSource ArcWall(
        long wallId,
        double centerX,
        double centerY,
        double radius,
        double startX,
        double startY,
        double endX,
        double endY,
        bool isCounterClockwise,
        double thickness = DefaultThicknessFeet,
        long levelId = 1) =>
        new(
            wallId,
            new PlanArc(
                new PlanPoint(centerX, centerY),
                radius,
                new PlanPoint(startX, startY),
                new PlanPoint(endX, endY),
                isCounterClockwise),
            thickness,
            levelId);

    internal static IReadOnlyList<WallSegmentSource> SquareWalls(double size = 4.0, double thickness = DefaultThicknessFeet) =>
    [
        LineWall(1, 0, 0, size, 0, thickness),
        LineWall(2, size, 0, size, size, thickness),
        LineWall(3, size, size, 0, size, thickness),
        LineWall(4, 0, size, 0, 0, thickness)
    ];

    internal static ContourLoop SquareLoop(double size = 4.0, double thickness = DefaultThicknessFeet)
    {
        var analysis = ContourChainBuilder.Build(SquareWalls(size, thickness), ContourDefaults.EndpointToleranceFeet);
        return analysis.ClosedLoops[0];
    }

    internal static IReadOnlyList<PlanPoint> OffsetSegmentStarts(OffsetLoop loop) =>
        loop.Segments.Select(segment => segment.Curve.Start).ToArray();

    internal static async Task AssertPointAsync(PlanPoint actual, double expectedX, double expectedY, string message)
    {
        await Assert.That(Math.Abs(actual.X - expectedX)).IsLessThan(Tolerance).Because(message);
        await Assert.That(Math.Abs(actual.Y - expectedY)).IsLessThan(Tolerance).Because(message);
    }

    internal static async Task AssertLengthAsync(double actual, double expected, string message) =>
        await Assert.That(Math.Abs(actual - expected)).IsLessThan(Tolerance).Because(message);

    internal static async Task AssertCornersAsync(
        IReadOnlyList<PlanPoint> actual,
        params (double X, double Y)[] expected)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Length);

        var remaining = expected.Select(point => new PlanPoint(point.X, point.Y)).ToList();
        foreach (var point in actual)
        {
            var index = remaining.FindIndex(candidate => candidate.DistanceTo(point) <= Tolerance);
            await Assert.That(index >= 0).IsTrue();
            remaining.RemoveAt(index);
        }

        await Assert.That(remaining.Count).IsEqualTo(0);
    }
}
