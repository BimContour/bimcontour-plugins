using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>The circular plan arc: the sweep direction, the offset radius change and the validation.</summary>
public sealed class PlanArcTests
{
    private const double HalfSqrtTwo = 0.7071067811865476;

    [Test]
    public async Task CounterClockwiseQuarterArc_LengthPointAndTangents()
    {
        var arc = QuarterCounterClockwise();

        await ContourTestData.AssertLengthAsync(arc.Length, Math.PI, "radius 2 times the quarter turn");
        await ContourTestData.AssertPointAsync(arc.PointAt(0), 2, 0, "start point");
        await ContourTestData.AssertPointAsync(arc.PointAt(0.5), 2 * HalfSqrtTwo, 2 * HalfSqrtTwo, "middle of the quarter arc");
        await ContourTestData.AssertPointAsync(arc.PointAt(1), 0, 2, "end point");
        await ContourTestData.AssertPointAsync(arc.TangentAt(0), 0, 1, "counter-clockwise tangent at the start");
        await ContourTestData.AssertPointAsync(arc.TangentAt(1), -1, 0, "counter-clockwise tangent at the end");
        await Assert.That(arc.Kind).IsEqualTo(PlanCurveKind.Arc);
        await Assert.That(arc.IsCounterClockwise).IsTrue();
    }

    [Test]
    public async Task ClockwiseQuarterArc_LengthPointAndTangents()
    {
        var arc = new PlanArc(new PlanPoint(0, 0), 2, new PlanPoint(2, 0), new PlanPoint(0, -2), false);

        await ContourTestData.AssertLengthAsync(arc.Length, Math.PI, "radius 2 times the quarter turn");
        await ContourTestData.AssertPointAsync(arc.PointAt(0.5), 2 * HalfSqrtTwo, -2 * HalfSqrtTwo, "middle of the clockwise arc");
        await ContourTestData.AssertPointAsync(arc.TangentAt(0), 0, -1, "clockwise tangent at the start");
        await ContourTestData.AssertPointAsync(arc.TangentAt(1), -1, 0, "clockwise tangent at the end: the arc continues to the west");
        await Assert.That(arc.IsCounterClockwise).IsFalse();
    }

    [Test]
    public async Task OffsetOfCounterClockwiseArc_MovesTheRadiusTowardTheCenter()
    {
        var offset = QuarterCounterClockwise().Offset(1);

        var offsetArc = offset as PlanArc;
        await Assert.That(offsetArc).IsNotNull();
        await ContourTestData.AssertLengthAsync(offsetArc!.Radius, 1, "positive offset shrinks a counter-clockwise arc");
        await ContourTestData.AssertPointAsync(offsetArc.Start, 1, 0, "the start slides along the radius");
        await ContourTestData.AssertPointAsync(offsetArc.End, 0, 1, "the end slides along the radius");
        await ContourTestData.AssertLengthAsync(offsetArc.Length, Math.PI / 2, "the sweep is kept");
    }

    [Test]
    public async Task NegativeOffsetOfCounterClockwiseArc_GrowsTheRadius()
    {
        var offset = QuarterCounterClockwise().Offset(-0.5);

        var offsetArc = offset as PlanArc;
        await Assert.That(offsetArc).IsNotNull();
        await ContourTestData.AssertLengthAsync(offsetArc!.Radius, 2.5, "negative offset grows a counter-clockwise arc");
        await ContourTestData.AssertPointAsync(offsetArc.Start, 2.5, 0, "the start slides outward");
        await ContourTestData.AssertPointAsync(offsetArc.End, 0, 2.5, "the end slides outward");
    }

    [Test]
    public async Task OffsetOfClockwiseArc_GrowsTheRadius()
    {
        var arc = new PlanArc(new PlanPoint(0, 0), 2, new PlanPoint(2, 0), new PlanPoint(0, -2), false);

        var offset = arc.Offset(1) as PlanArc;
        var shrunk = arc.Offset(-1) as PlanArc;

        await Assert.That(offset).IsNotNull();
        await Assert.That(shrunk).IsNotNull();
        await ContourTestData.AssertLengthAsync(offset!.Radius, 3, "the left side of a clockwise arc is outside the circle");
        await ContourTestData.AssertPointAsync(offset.Start, 3, 0, "the start slides outward");
        await ContourTestData.AssertPointAsync(offset.End, 0, -3, "the end slides outward");
        await ContourTestData.AssertLengthAsync(shrunk!.Radius, 1, "the right side of a clockwise arc is inside the circle");
    }

    [Test]
    public async Task CollapsedRadius_Throws()
    {
        await Assert.That(() => QuarterCounterClockwise().Offset(2.5)).Throws<ArgumentException>();
        await Assert.That(() => QuarterCounterClockwise().Offset(2)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Reversed_SwapsTheEndsAndTheDirection()
    {
        var reversed = (PlanArc)QuarterCounterClockwise().Reversed();

        await ContourTestData.AssertPointAsync(reversed.Start, 0, 2, "the reversed arc starts at the old end");
        await ContourTestData.AssertPointAsync(reversed.End, 2, 0, "the reversed arc ends at the old start");
        await ContourTestData.AssertPointAsync(reversed.PointAt(0.5), 2 * HalfSqrtTwo, 2 * HalfSqrtTwo, "the reversed arc is the same curve");
        await Assert.That(reversed.IsCounterClockwise).IsFalse();
        await ContourTestData.AssertLengthAsync(reversed.Length, Math.PI, "reversal keeps the length");
    }

    [Test]
    public async Task IsTangentTo_ComparesTheJointTangents()
    {
        var arc = QuarterCounterClockwise();
        var tangentLine = new PlanLine(new PlanPoint(0, 2), new PlanPoint(-5, 2));
        var perpendicularLine = new PlanLine(new PlanPoint(0, 2), new PlanPoint(0, 7));

        await Assert.That(arc.IsTangentTo(tangentLine, 1e-9)).IsTrue();
        await Assert.That(arc.IsTangentTo(perpendicularLine, 1e-9)).IsFalse();
    }

    [Test]
    public async Task PointOffTheCircle_Throws()
    {
        await Assert.That(() => new PlanArc(new PlanPoint(0, 0), 2, new PlanPoint(3, 0), new PlanPoint(0, 2), true))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task ZeroSweep_Throws()
    {
        await Assert.That(() => new PlanArc(new PlanPoint(0, 0), 2, new PlanPoint(2, 0), new PlanPoint(2, 0), true))
            .Throws<ArgumentException>();
    }

    private static PlanArc QuarterCounterClockwise() =>
        new(new PlanPoint(0, 0), 2, new PlanPoint(2, 0), new PlanPoint(0, 2), true);
}
