using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>The plan point as a point and as a vector: length, normalization, normals and products.</summary>
public sealed class PlanPointTests
{
    [Test]
    public async Task Length_ReturnsEuclideanLength()
    {
        var point = new PlanPoint(3, 4);

        await Assert.That(point.Length).IsEqualTo(5.0);
    }

    [Test]
    public async Task Normalized_ReturnsUnitVector()
    {
        var normalized = new PlanPoint(3, 4).Normalized();

        await ContourTestData.AssertPointAsync(normalized, 0.6, 0.8, "unit vector of (3; 4)");
        await Assert.That(normalized.Length).IsEqualTo(1.0);
    }

    [Test]
    public async Task Normalized_OfZeroVector_IsZero()
    {
        var normalized = new PlanPoint(0, 0).Normalized();

        await ContourTestData.AssertPointAsync(normalized, 0, 0, "the zero vector has no direction");
    }

    [Test]
    public async Task LeftNormal_IsTurnedNinetyDegreesCounterClockwise()
    {
        await ContourTestData.AssertPointAsync(new PlanPoint(1, 0).LeftNormal(), 0, 1, "east turns to north");
        await ContourTestData.AssertPointAsync(new PlanPoint(0, 1).LeftNormal(), -1, 0, "north turns to west");
        await ContourTestData.AssertPointAsync(new PlanPoint(3, 4).LeftNormal(), -0.8, 0.6, "scaled direction stays unit");
    }

    [Test]
    public async Task DistanceTo_AndIsAlmostEqual_UseThePlanDistance()
    {
        var first = new PlanPoint(1, 2);
        var second = new PlanPoint(4, 6);

        await Assert.That(first.DistanceTo(second)).IsEqualTo(5.0);
        await Assert.That(second.DistanceTo(first)).IsEqualTo(5.0);
        await Assert.That(first.IsAlmostEqual(second, 5.1)).IsTrue();
        await Assert.That(first.IsAlmostEqual(second, 4.9)).IsFalse();
    }

    [Test]
    public async Task DotAndCross_FollowThePlaneAlgebra()
    {
        var first = new PlanPoint(2, 3);
        var second = new PlanPoint(4, -1);

        await Assert.That(first.Dot(second)).IsEqualTo(5.0);
        await Assert.That(first.Cross(second)).IsEqualTo(-14.0);
        await Assert.That(second.Cross(first)).IsEqualTo(14.0);
    }

    [Test]
    public async Task OperatorsAndMidpoint_TranslateAndScaleThePoint()
    {
        var sum = new PlanPoint(1, 2) + new PlanPoint(3, 4);
        var difference = new PlanPoint(1, 2) - new PlanPoint(3, 4);
        var scaled = new PlanPoint(1, 2) * 2.5;
        var midpoint = PlanPoint.Midpoint(new PlanPoint(1, 2), new PlanPoint(5, 6));

        await ContourTestData.AssertPointAsync(sum, 4, 6, "vector addition");
        await ContourTestData.AssertPointAsync(difference, -2, -2, "vector subtraction");
        await ContourTestData.AssertPointAsync(scaled, 2.5, 5, "vector scaling");
        await ContourTestData.AssertPointAsync(midpoint, 3, 4, "segment midpoint");
    }
}
