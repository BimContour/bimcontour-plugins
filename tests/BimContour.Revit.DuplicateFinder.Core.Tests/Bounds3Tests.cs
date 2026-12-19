using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

public sealed class Bounds3Tests
{
    private const double Epsilon = 1e-9;

    private static Bounds3 Box(double minX, double minY, double minZ, double maxX, double maxY, double maxZ) =>
        new(new Point3(minX, minY, minZ), new Point3(maxX, maxY, maxZ));

    private static async Task AssertClose(double actual, double expected)
    {
        await Assert.That(Math.Abs(actual - expected)).IsLessThan(Epsilon);
    }

    [Test]
    public async Task Constructor_SwappedCorners_AreNormalized()
    {
        // A Revit bounding box can report the corners in any order; Min/Max must still be min/max.
        var box = new Bounds3(new Point3(3, 2, 1), new Point3(-1, -2, -3));

        await Assert.That(box.Min).IsEqualTo(new Point3(-1, -2, -3));
        await Assert.That(box.Max).IsEqualTo(new Point3(3, 2, 1));
        await Assert.That(box.IsEmpty).IsFalse();
    }

    [Test]
    public async Task Empty_HasNoSizeCenterOrVolume()
    {
        await Assert.That(Bounds3.Empty.IsEmpty).IsTrue();
        await Assert.That(Bounds3.Empty.IsValid).IsFalse();
        await Assert.That(Bounds3.Empty.Size).IsEqualTo(Point3.All(0));
        await Assert.That(Bounds3.Empty.Center).IsEqualTo(Point3.All(0));
        await AssertClose(Bounds3.Empty.Volume, 0);
    }

    [Test]
    public async Task SizeAndCenter_AreDerivedFromMinAndMax()
    {
        var box = Box(1, 2, 3, 4, 6, 11);

        await Assert.That(box.Size).IsEqualTo(new Point3(3, 4, 8));
        await Assert.That(box.Center).IsEqualTo(new Point3(2.5, 4, 7));
    }

    [Test]
    public async Task Volume_IsTheProductOfTheExtents()
    {
        await AssertClose(Box(0, 0, 0, 2, 3, 4).Volume, 24);
    }

    [Test]
    public async Task Volume_OfFlatAndDegenerateBoxes_IsZero()
    {
        // An element measured with zero thickness and a point box have no volume at all.
        await AssertClose(Box(0, 0, 10, 4, 4, 10).Volume, 0);
        await AssertClose(Box(5, 5, 5, 5, 5, 5).Volume, 0);
    }

    [Test]
    public async Task OverlapVolume_OfDisjointBoxes_IsZero()
    {
        var first = Box(0, 0, 0, 1, 1, 1);
        var second = Box(2, 0, 0, 3, 1, 1);

        await AssertClose(first.OverlapVolume(second), 0);
        await AssertClose(second.OverlapVolume(first), 0);
    }

    [Test]
    public async Task OverlapVolume_OfBoxesTouchingByAFace_IsZero()
    {
        // The boxes share only the x = 1 face: a shared face is not a shared volume.
        await AssertClose(Box(0, 0, 0, 1, 1, 1).OverlapVolume(Box(1, 0, 0, 2, 1, 1)), 0);
    }

    [Test]
    public async Task OverlapVolume_OfPartiallyOverlappingBoxes_IsTheSharedVolume()
    {
        // Shifted by half a cube: the shared part is 0.5 × 1 × 1.
        var overlap = Box(0, 0, 0, 1, 1, 1).OverlapVolume(Box(0.5, 0, 0, 1.5, 1, 1));

        await AssertClose(overlap, 0.5);
    }

    [Test]
    public async Task OverlapVolume_OfNestedBoxes_IsTheSmallerVolume()
    {
        var outer = Box(0, 0, 0, 2, 2, 2);
        var inner = Box(0.5, 0.5, 0.5, 1, 1, 1);

        await AssertClose(outer.OverlapVolume(inner), 0.125);
        await AssertClose(inner.OverlapVolume(outer), 0.125);
    }

    [Test]
    public async Task OverlapVolume_WithAnEmptyBox_IsZero()
    {
        var box = Box(0, 0, 0, 1, 1, 1);

        await AssertClose(Bounds3.Empty.OverlapVolume(box), 0);
        await AssertClose(box.OverlapVolume(Bounds3.Empty), 0);
    }

    [Test]
    public async Task Padded_GrowsEveryAxisByTheSameOffset()
    {
        var padded = Box(0, 0, 0, 10, 10, 10).Padded(2);

        await Assert.That(padded.Min).IsEqualTo(new Point3(-2, -2, -2));
        await Assert.That(padded.Max).IsEqualTo(new Point3(12, 12, 12));
        await Assert.That(padded.Size).IsEqualTo(new Point3(14, 14, 14));
    }

    [Test]
    public async Task Padded_NegativeOrZeroPadding_DoesNotShrinkTheBox()
    {
        var box = Box(0, 0, 0, 10, 10, 10);

        await Assert.That(box.Padded(-5)).IsEqualTo(box);
        await Assert.That(box.Padded(0)).IsEqualTo(box);
    }

    [Test]
    public async Task Padded_OnEmptyBox_StaysEmpty()
    {
        await Assert.That(Bounds3.Empty.Padded(5).IsEmpty).IsTrue();
    }

    [Test]
    public async Task IsValid_FlatAndDegenerateBoxes_AreNotValid()
    {
        var flat = Box(0, 0, 10, 4, 4, 10); // zero thickness
        var line = Box(0, 0, 0, 0, 4, 4); // zero width
        var point = Box(5, 5, 5, 5, 5, 5); // a point

        await Assert.That(flat.IsEmpty).IsFalse();
        await Assert.That(flat.IsValid).IsFalse();
        await Assert.That(line.IsValid).IsFalse();
        await Assert.That(point.IsEmpty).IsFalse();
        await Assert.That(point.IsValid).IsFalse();
    }

    [Test]
    public async Task IsValid_BoxWithPositiveExtentOnEveryAxis_IsValid()
    {
        await Assert.That(Box(0, 0, 0, 3, 4, 12).IsValid).IsTrue();
    }

    [Test]
    public async Task Union_UsesTheSmallestContainingBox()
    {
        var union = Box(0, 0, 0, 1, 1, 1).Union(Box(2, -3, 0.5, 5, 2, 4));

        await Assert.That(union.Min).IsEqualTo(new Point3(0, -3, 0));
        await Assert.That(union.Max).IsEqualTo(new Point3(5, 2, 4));
    }

    [Test]
    public async Task Union_WithAnEmptyBox_ReturnsTheOtherBox()
    {
        var box = Box(1, 2, 3, 4, 5, 6);

        await Assert.That(Bounds3.Empty.Union(box)).IsEqualTo(box);
        await Assert.That(box.Union(Bounds3.Empty)).IsEqualTo(box);
    }
}
