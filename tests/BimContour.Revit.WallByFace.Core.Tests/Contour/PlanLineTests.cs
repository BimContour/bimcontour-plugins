using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>The straight plan segment: its length, direction, offsetting and reversal.</summary>
public sealed class PlanLineTests
{
    [Test]
    public async Task LengthPointAtAndTangent_FollowTheDirection()
    {
        var line = new PlanLine(new PlanPoint(0, 0), new PlanPoint(3, 4));

        await ContourTestData.AssertLengthAsync(line.Length, 5, "length of the (0; 0) -> (3; 4) segment");
        await ContourTestData.AssertPointAsync(line.PointAt(0.5), 1.5, 2, "midpoint");
        await ContourTestData.AssertPointAsync(line.TangentAt(0), 0.6, 0.8, "unit direction at the start");
        await ContourTestData.AssertPointAsync(line.TangentAt(1), 0.6, 0.8, "the direction of a line is constant");
        await Assert.That(line.Kind).IsEqualTo(PlanCurveKind.Line);
    }

    [Test]
    public async Task Offset_ShiftsTheLineAlongTheLeftNormal()
    {
        var line = new PlanLine(new PlanPoint(0, 0), new PlanPoint(10, 0));

        var left = line.Offset(2);
        var right = line.Offset(-2);

        await ContourTestData.AssertPointAsync(left.Start, 0, 2, "positive offset of the eastward line goes north");
        await ContourTestData.AssertPointAsync(left.End, 10, 2, "both ends move by the same normal");
        await ContourTestData.AssertPointAsync(right.Start, 0, -2, "negative offset goes south");
        await ContourTestData.AssertPointAsync(right.End, 10, -2, "both ends move by the same normal");
        await ContourTestData.AssertLengthAsync(left.Length, 10, "offsetting keeps the length");
    }

    [Test]
    public async Task Reversed_SwapsTheEndpoints()
    {
        var line = new PlanLine(new PlanPoint(1, 2), new PlanPoint(4, 6));
        var reversed = line.Reversed();

        await ContourTestData.AssertPointAsync(reversed.Start, 4, 6, "the reversed line starts at the old end");
        await ContourTestData.AssertPointAsync(reversed.End, 1, 2, "the reversed line ends at the old start");
        await ContourTestData.AssertLengthAsync(reversed.Length, 5, "reversal keeps the length");
        await ContourTestData.AssertPointAsync(reversed.TangentAt(0), -0.6, -0.8, "reversal flips the tangent");
    }

    [Test]
    public async Task IsTangentTo_ComparesTheJointTangents()
    {
        var first = new PlanLine(new PlanPoint(0, 0), new PlanPoint(5, 0));
        var collinear = new PlanLine(new PlanPoint(5, 0), new PlanPoint(10, 0));
        var perpendicular = new PlanLine(new PlanPoint(5, 0), new PlanPoint(5, 5));
        var opposite = new PlanLine(new PlanPoint(5, 0), new PlanPoint(0, 0));

        await Assert.That(first.IsTangentTo(collinear, 1e-9)).IsTrue();
        await Assert.That(first.IsTangentTo(perpendicular, 1e-9)).IsFalse();
        await Assert.That(first.IsTangentTo(opposite, 1e-9)).IsFalse();
    }

    [Test]
    public async Task ZeroLengthLine_Throws()
    {
        await Assert.That(() => new PlanLine(new PlanPoint(2, 2), new PlanPoint(2, 2))).Throws<ArgumentException>();
    }
}
