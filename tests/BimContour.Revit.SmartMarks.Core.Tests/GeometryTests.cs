using BimContour.Revit.SmartMarks.Core.Geometry;

namespace BimContour.Revit.SmartMarks.Core.Tests;

/// <summary>The plan primitives: rectangle predicates, polygon containment and boundary distance.</summary>
public sealed class GeometryTests
{
    [Test]
    public async Task Rect_IntersectsWith_TouchingEdgeCountsAsIntersection()
    {
        var left = new PlanRect(0, 0, 10, 10);
        var right = new PlanRect(10, 0, 20, 10);

        await Assert.That(left.IntersectsWith(right)).IsTrue();
        await Assert.That(left.DistanceTo(right)).IsEqualTo(0.0);
    }

    [Test]
    public async Task Rect_ContainsAndDistance_Work()
    {
        var rect = new PlanRect(0, 0, 10, 10);

        await Assert.That(rect.Contains(new PlanPoint(5, 5))).IsTrue();
        await Assert.That(rect.Contains(new PlanPoint(-1, 5))).IsFalse();
        await Assert.That(rect.DistanceTo(new PlanPoint(-3, 4))).IsEqualTo(3.0);
    }

    [Test]
    public async Task Polygon_Rectangle_ContainsInsidePointAndRect()
    {
        var polygon = Rectangle(0, 0, 100, 100);

        await Assert.That(polygon.Contains(new PlanPoint(50, 50))).IsTrue();
        await Assert.That(polygon.Contains(new PlanRect(10, 10, 20, 20))).IsTrue();
        await Assert.That(polygon.Contains(new PlanRect(-10, 10, 20, 20))).IsFalse();
        await Assert.That(polygon.Bounds.MaxX).IsEqualTo(100.0);
        await Assert.That(polygon.Area).IsEqualTo(10_000.0);
    }

    [Test]
    public async Task Polygon_ConcaveNotch_RejectsRectSpanningIt()
    {
        // A U-shaped room: the notch opens from the top, the candidate rectangle bridges both arms.
        var polygon = new PlanPolygon(new[]
        {
            new PlanPoint(0, 0),
            new PlanPoint(100, 0),
            new PlanPoint(100, 100),
            new PlanPoint(70, 100),
            new PlanPoint(70, 30),
            new PlanPoint(30, 30),
            new PlanPoint(30, 100),
            new PlanPoint(0, 100)
        });

        await Assert.That(polygon.Contains(new PlanRect(10, 40, 20, 60))).IsTrue();
        await Assert.That(polygon.Contains(new PlanRect(20, 60, 80, 80))).IsFalse();
    }

    [Test]
    public async Task Polygon_DistanceToRect_IsTheGapToTheBoundary()
    {
        var polygon = Rectangle(0, 0, 100, 100);
        var rect = new PlanRect(40, 40, 60, 60);

        await Assert.That(polygon.DistanceTo(rect)).IsEqualTo(40.0);
    }

    [Test]
    public async Task Polygon_TryRayHit_FindsNearestBoundary()
    {
        var polygon = Rectangle(0, 0, 100, 100);

        var found = polygon.TryRayHit(new PlanPoint(50, 50), new PlanPoint(1, 0), out var hit, out var distance);

        await Assert.That(found).IsTrue();
        await Assert.That(distance).IsEqualTo(50.0);
        await Assert.That(hit.X).IsEqualTo(100.0);
    }

    [Test]
    public async Task RectIndex_Query_ReturnsOverlappingRectanglesOnly()
    {
        var index = new PlanRectIndex(100);
        index.Add(new PlanRect(0, 0, 50, 50));
        index.Add(new PlanRect(500, 500, 550, 550));

        var results = new List<int>();
        index.Query(new PlanRect(40, 40, 60, 60), results, new HashSet<int>());

        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0]).IsEqualTo(0);
    }

    private static PlanPolygon Rectangle(double minX, double minY, double maxX, double maxY) =>
        new(new[]
        {
            new PlanPoint(minX, minY),
            new PlanPoint(maxX, minY),
            new PlanPoint(maxX, maxY),
            new PlanPoint(minX, maxY)
        });
}
