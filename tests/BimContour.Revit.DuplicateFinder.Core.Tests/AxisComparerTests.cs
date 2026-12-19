using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;
using BimContour.Revit.DuplicateFinder.Core.Units;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     The axis comparison: the location axes of two linear elements lie on one line, so a sloped copy
///     of a beam is recognised even though its box no longer coincides.
/// </summary>
public sealed class AxisComparerTests
{
    /// <summary>A horizontal axis of the given millimetre length along X.</summary>
    private static Axis3 Horizontal(double startXmm, double endXmm, double zmm = 0) => new(
        new Point3(UnitConverter.MillimetersToFeet(startXmm), 0, UnitConverter.MillimetersToFeet(zmm)),
        new Point3(UnitConverter.MillimetersToFeet(endXmm), 0, UnitConverter.MillimetersToFeet(zmm)));

    [Test]
    public async Task IdenticalAxes_AreAMatch()
    {
        var match = AxisComparer.Compare(
            Horizontal(-50000, -1000),
            Horizontal(-50000, -1000),
            TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsTrue();
        await Assert.That(match.AngleDegrees).IsLessThan(0.001);
        await Assert.That(match.Distance).IsLessThan(TestData.Tolerance20Mm);
        await AssertClose(match.OverlapRatio, 1.0);
    }

    [Test]
    public async Task SlopedCopyOfTheSameBeam_IsAMatch()
    {
        var first = new Axis3(
            new Point3(UnitConverter.MillimetersToFeet(-67423.61), UnitConverter.MillimetersToFeet(-12209.2), UnitConverter.MillimetersToFeet(-2850)),
            new Point3(UnitConverter.MillimetersToFeet(-16113.61), UnitConverter.MillimetersToFeet(-12209.2), UnitConverter.MillimetersToFeet(-2850)));
        var second = new Axis3(
            new Point3(UnitConverter.MillimetersToFeet(-18030.54), UnitConverter.MillimetersToFeet(-12209.2), UnitConverter.MillimetersToFeet(-2850)),
            new Point3(UnitConverter.MillimetersToFeet(-67423.61), UnitConverter.MillimetersToFeet(-12209.2), UnitConverter.MillimetersToFeet(-3150)));

        var match = AxisComparer.Compare(first, second, UnitConverter.MillimetersToFeet(50));

        await Assert.That(match.IsMatch).IsTrue();
        await Assert.That(match.AngleDegrees).IsLessThan(AxisComparer.MaximumAngleDegrees);
        await Assert.That(match.Distance).IsLessThan(UnitConverter.MillimetersToFeet(50));
        await Assert.That(match.OverlapRatio).IsGreaterThan(AxisComparer.MinimumOverlapRatio);
    }

    [Test]
    public async Task ParallelAxesThreeMetresApart_AreNotAMatch()
    {
        var first = Horizontal(-5000, 5000);
        var second = new Axis3(
            new Point3(UnitConverter.MillimetersToFeet(-5000), UnitConverter.MillimetersToFeet(3000), 0),
            new Point3(UnitConverter.MillimetersToFeet(5000), UnitConverter.MillimetersToFeet(3000), 0));

        var match = AxisComparer.Compare(first, second, TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(match.Distance).IsGreaterThan(UnitConverter.MillimetersToFeet(2999));
    }

    [Test]
    public async Task ParallelAxesFortyMillimetresApart_MatchOnlyWithinTheTolerance()
    {
        var first = Horizontal(-5000, 5000);
        var second = new Axis3(
            new Point3(UnitConverter.MillimetersToFeet(-5000), UnitConverter.MillimetersToFeet(40), 0),
            new Point3(UnitConverter.MillimetersToFeet(5000), UnitConverter.MillimetersToFeet(40), 0));

        await Assert.That(AxisComparer.Compare(first, second, TestData.Tolerance20Mm).IsMatch).IsFalse();
        await Assert.That(AxisComparer.Compare(first, second, UnitConverter.MillimetersToFeet(50)).IsMatch).IsTrue();
    }

    [Test]
    public async Task AxesCrossingAtARightAngle_AreNotAMatch()
    {
        var first = Horizontal(-5000, 5000);
        var second = new Axis3(new Point3(0, 0, UnitConverter.MillimetersToFeet(-5000)), new Point3(0, 0, UnitConverter.MillimetersToFeet(5000)));

        var match = AxisComparer.Compare(first, second, TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(match.AngleDegrees).IsGreaterThan(89);
    }

    [Test]
    public async Task AxesMeetingEndToEnd_AreNotAMatch()
    {
        // Two collinear beams split at a node share no length: the second one does not duplicate the first.
        var match = AxisComparer.Compare(Horizontal(-5000, 0), Horizontal(0, 5000), TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(match.Distance).IsLessThan(TestData.Tolerance20Mm);
        await Assert.That(match.OverlapRatio).IsEqualTo(0);
    }

    [Test]
    public async Task AxesDivergingByFiveDegrees_AreNotAMatch()
    {
        var first = Horizontal(-5000, 5000);
        var radians = 5 * Math.PI / 180;
        var second = new Axis3(
            new Point3(UnitConverter.MillimetersToFeet(-5000), 0, 0),
            new Point3(
                UnitConverter.MillimetersToFeet(-5000) + UnitConverter.MillimetersToFeet(10000) * Math.Cos(radians),
                UnitConverter.MillimetersToFeet(10000) * Math.Sin(radians),
                0));

        var match = AxisComparer.Compare(first, second, TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(match.AngleDegrees).IsGreaterThan(AxisComparer.MaximumAngleDegrees);
    }

    [Test]
    public async Task MissingAxis_IsNotAMatch()
    {
        var match = AxisComparer.Compare(default, Horizontal(-5000, 5000), TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(ReferenceEquals(match, AxisMatch.None)).IsTrue();
    }

    private static async Task AssertClose(double actual, double expected, double epsilon = 1e-6)
    {
        await Assert.That(Math.Abs(actual - expected)).IsLessThan(epsilon);
    }
}
