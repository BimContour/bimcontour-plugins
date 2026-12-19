using BimContour.Revit.LinkedElementFinder.Core.Geometry;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class Affine3Tests
{
    private const double Tolerance = 1e-9;

    [Test]
    public async Task Identity_MapsEveryPointToItself()
    {
        var point = new Point3(12, -3, 7);

        var mapped = Affine3.Identity.TransformPoint(point);

        await Assert.That(mapped).IsEqualTo(point);
        await Assert.That(Affine3.Identity.IsIdentity).IsTrue();
    }

    [Test]
    public async Task TransformPoint_AppliesOriginAndScaledBases()
    {
        // point → origin + basisX·x + basisY·y + basisZ·z, like Revit's Transform.OfPoint.
        var transform = new Affine3(
            new Point3(10, 20, 30),
            new Point3(2, 0, 0),
            new Point3(0, 3, 0),
            new Point3(0, 0, 4));

        var mapped = transform.TransformPoint(new Point3(1, 1, 1));

        await Assert.That(mapped.X).IsEqualTo(12.0);
        await Assert.That(mapped.Y).IsEqualTo(23.0);
        await Assert.That(mapped.Z).IsEqualTo(34.0);
        await Assert.That(transform.IsIdentity).IsFalse();
    }

    [Test]
    public async Task TransformPoint_RotationAndTranslation_AreBothApplied()
    {
        // 90° around Z (x, y) → (−y, x), then shift by (5, 7, 9).
        var quarterTurn = new Affine3(
            new Point3(5, 7, 9),
            new Point3(0, 1, 0),
            new Point3(-1, 0, 0),
            new Point3(0, 0, 1));

        var mapped = quarterTurn.TransformPoint(new Point3(1, 2, 3));

        await Assert.That(mapped.X).IsEqualTo(3.0);
        await Assert.That(mapped.Y).IsEqualTo(8.0);
        await Assert.That(mapped.Z).IsEqualTo(12.0);
    }

    [Test]
    public async Task IsIdentity_IsFalseForOffsetOrNonUnitBasis()
    {
        var shifted = new Affine3(new Point3(1, 0, 0), new Point3(1, 0, 0), new Point3(0, 1, 0), new Point3(0, 0, 1));
        var scaled = new Affine3(Point3.All(0), new Point3(2, 0, 0), new Point3(0, 1, 0), new Point3(0, 0, 1));

        await Assert.That(shifted.IsIdentity).IsFalse();
        await Assert.That(scaled.IsIdentity).IsFalse();
    }

    [Test]
    public async Task TransformPoint_PreservesDistanceForOrthonormalBasis()
    {
        var quarterTurn = new Affine3(Point3.All(0), new Point3(0, 1, 0), new Point3(-1, 0, 0), new Point3(0, 0, 1));
        var first = new Point3(1, 2, 3);
        var second = new Point3(4, 0, -2);

        var distance = quarterTurn.TransformPoint(first).DistanceTo(quarterTurn.TransformPoint(second));

        await Assert.That(Math.Abs(distance - first.DistanceTo(second))).IsLessThan(Tolerance);
    }
}
