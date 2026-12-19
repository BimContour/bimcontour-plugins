using BimContour.Revit.SmartContour.Core.Crop;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The short-step simplifier: only outward merges, no edge shorter than the threshold.</summary>
public sealed class RectilinearStepSimplifierTests
{
    [Test]
    public async Task Simplify_RemovesShortEdge_AndOnlyExpands()
    {
        var polygon = new List<PlanPoint>
        {
            new(0, 0),
            new(10, 0),
            new(10, 9.6),
            new(10.4, 9.6),
            new(10.4, 10),
            new(0, 10)
        };
        var areaBefore = Math.Abs(PlanarGeometry.SignedArea(polygon));

        var cleaned = RectilinearStepSimplifier.Simplify(polygon, 1.0);

        await Assert.That(cleaned.Count).IsEqualTo(4);
        await Assert.That(MinimumEdge(cleaned)).IsGreaterThanOrEqualTo(1.0);
        await Assert.That(Math.Abs(PlanarGeometry.SignedArea(cleaned))).IsGreaterThanOrEqualTo(areaBefore);
    }

    [Test]
    public async Task Simplify_ZeroThreshold_ReturnsInputUnchanged()
    {
        var polygon = new List<PlanPoint> { new(0, 0), new(10, 0), new(10, 10), new(0, 10) };

        var result = RectilinearStepSimplifier.Simplify(polygon, 0.0);

        await Assert.That(result.Count).IsEqualTo(polygon.Count);
    }

    [Test]
    public async Task Simplify_ShortPolygon_ReturnsInputUnchanged()
    {
        var polygon = new List<PlanPoint> { new(0, 0), new(10, 0), new(0, 10) };

        var result = RectilinearStepSimplifier.Simplify(polygon, 1.0);

        await Assert.That(result.Count).IsEqualTo(3);
    }

    private static double MinimumEdge(IReadOnlyList<PlanPoint> points)
    {
        var minimum = double.MaxValue;
        for (var index = 0; index < points.Count; index++)
            minimum = Math.Min(minimum, points[index].DistanceTo(points[(index + 1) % points.Count]));
        return minimum;
    }
}
