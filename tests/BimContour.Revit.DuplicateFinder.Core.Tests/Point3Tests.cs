using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

public sealed class Point3Tests
{
    [Test]
    public async Task Equals_ComparesEveryCoordinate()
    {
        var point = new Point3(1, 2, 3);

        await Assert.That(point).IsEqualTo(new Point3(1, 2, 3));
        await Assert.That(point).IsNotEqualTo(new Point3(1, 2, 3.000001));
        await Assert.That(point.Equals((object)new Point3(1, 2, 3))).IsTrue();
    }

    [Test]
    public async Task All_FillsEveryCoordinate()
    {
        var point = Point3.All(4.5);

        await Assert.That(point.X).IsEqualTo(4.5);
        await Assert.That(point.Y).IsEqualTo(4.5);
        await Assert.That(point.Z).IsEqualTo(4.5);
    }
}
