using BimContour.Revit.LinkedElementFinder.Core.Geometry;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class Bounds3Tests
{
    private const double Tolerance = 1e-9;

    private static Bounds3 Box(double minX, double minY, double minZ, double maxX, double maxY, double maxZ) =>
        new(new Point3(minX, minY, minZ), new Point3(maxX, maxY, maxZ));

    private static async Task AssertPoint(Point3 actual, double x, double y, double z, double tolerance = Tolerance)
    {
        await Assert.That(Math.Abs(actual.X - x)).IsLessThan(tolerance);
        await Assert.That(Math.Abs(actual.Y - y)).IsLessThan(tolerance);
        await Assert.That(Math.Abs(actual.Z - z)).IsLessThan(tolerance);
    }

    [Test]
    public async Task Empty_HasNoSizeAndIsNotValid()
    {
        var empty = Bounds3.Empty;

        await Assert.That(empty.IsEmpty).IsTrue();
        await Assert.That(empty.IsValid).IsFalse();
        await Assert.That(empty.Size).IsEqualTo(Point3.All(0));
        await Assert.That(empty.Center).IsEqualTo(Point3.All(0));
        await Assert.That(empty.Diagonal).IsEqualTo(0.0);
    }

    [Test]
    public async Task PointBox_IsNotValid()
    {
        var point = new Bounds3(new Point3(5, 5, 5), new Point3(5, 5, 5));

        await Assert.That(point.IsEmpty).IsFalse();
        await Assert.That(point.IsValid).IsFalse();
        await Assert.That(point.Size).IsEqualTo(Point3.All(0));
    }

    [Test]
    public async Task FlatBox_IsNotValid()
    {
        // A floor slab box measured with zero thickness: the section box must not be fitted to it.
        var flat = Box(0, 0, 10, 4, 4, 10);

        await Assert.That(flat.IsEmpty).IsFalse();
        await Assert.That(flat.IsValid).IsFalse();
    }

    [Test]
    public async Task ValidBox_ExposesSizeCenterAndDiagonal()
    {
        var box = Box(0, 0, 0, 3, 4, 12);

        await Assert.That(box.IsValid).IsTrue();
        await Assert.That(box.Size).IsEqualTo(new Point3(3, 4, 12));
        await Assert.That(box.Center).IsEqualTo(new Point3(1.5, 2, 6));
        await Assert.That(Math.Abs(box.Diagonal - 13.0)).IsLessThan(Tolerance);
    }

    [Test]
    public async Task Union_WithEmpty_ReturnsTheOtherBox()
    {
        var box = Box(1, 2, 3, 4, 5, 6);

        await Assert.That(Bounds3.Empty.Union(box)).IsEqualTo(box);
        await Assert.That(box.Union(Bounds3.Empty)).IsEqualTo(box);
    }

    [Test]
    public async Task Union_OfTwoBoxes_IsTheSmallestContainingBox()
    {
        var first = Box(0, 0, 0, 1, 1, 1);
        var second = Box(2, -3, 0.5, 5, 2, 4);

        var union = first.Union(second);

        await Assert.That(union.Min).IsEqualTo(new Point3(0, -3, 0));
        await Assert.That(union.Max).IsEqualTo(new Point3(5, 2, 4));
    }

    [Test]
    public async Task Padded_GrowsEveryAxisByItsOwnOffset()
    {
        var box = Box(0, 0, 0, 10, 10, 10);

        var padded = box.Padded(1, 2, 3);

        await Assert.That(padded.Min).IsEqualTo(new Point3(-1, -2, -3));
        await Assert.That(padded.Max).IsEqualTo(new Point3(11, 12, 13));
    }

    [Test]
    public async Task Padded_NegativeOffsets_DoNotShrinkTheBox()
    {
        var box = Box(0, 0, 0, 10, 10, 10);

        var padded = box.Padded(-5, -5, -5);

        await Assert.That(padded).IsEqualTo(box);
    }

    [Test]
    public async Task Padded_OnEmptyBox_StaysEmpty()
    {
        await Assert.That(Bounds3.Empty.Padded(1, 1, 1).IsEmpty).IsTrue();
    }

    [Test]
    public async Task WithMinimumExtent_ExpandsPointAroundItsCenter()
    {
        // A MEP point with no size: the section box is grown symmetrically, the centre stays put.
        var point = new Bounds3(new Point3(5, 10, 15), new Point3(5, 10, 15));

        var expanded = point.WithMinimumExtent(2);

        await Assert.That(expanded.Size).IsEqualTo(Point3.All(2));
        await Assert.That(expanded.Center).IsEqualTo(new Point3(5, 10, 15));
    }

    [Test]
    public async Task WithMinimumExtent_ExpandsOnlyTheSmallAxes()
    {
        var box = Box(0, 0, 0, 1, 0.5, 4);

        var expanded = box.WithMinimumExtent(2);

        await Assert.That(expanded.Size).IsEqualTo(new Point3(2, 2, 4));
        await Assert.That(expanded.Center).IsEqualTo(new Point3(0.5, 0.25, 2));
    }

    [Test]
    public async Task WithMinimumExtent_NonPositiveExtent_IsIgnored()
    {
        var box = Box(0, 0, 0, 3, 3, 3);

        await Assert.That(box.WithMinimumExtent(0)).IsEqualTo(box);
        await Assert.That(box.WithMinimumExtent(-2)).IsEqualTo(box);
    }

    [Test]
    public async Task WithMinimumExtent_OnEmptyBox_StaysEmpty()
    {
        await Assert.That(Bounds3.Empty.WithMinimumExtent(5).IsEmpty).IsTrue();
    }

    [Test]
    public async Task Transform_Identity_KeepsTheBox()
    {
        var box = Box(1, 2, 3, 4, 5, 6);

        var transformed = box.Transform(Affine3.Identity);

        await Assert.That(transformed.Min).IsEqualTo(box.Min);
        await Assert.That(transformed.Max).IsEqualTo(box.Max);
    }

    [Test]
    public async Task Transform_Translation_ShiftsTheBox()
    {
        var box = Box(1, 2, 3, 4, 5, 6);
        var shift = new Affine3(new Point3(10, -2, 0.5), new Point3(1, 0, 0), new Point3(0, 1, 0), new Point3(0, 0, 1));

        var transformed = box.Transform(shift);

        await Assert.That(transformed.Min).IsEqualTo(new Point3(11, 0, 3.5));
        await Assert.That(transformed.Max).IsEqualTo(new Point3(14, 3, 6.5));
    }

    [Test]
    public async Task Transform_QuarterTurnAroundZ_RotatesAllCorners()
    {
        // A linked model rotated by 90°: (x, y, z) → (−y, x, z), so the axis-aligned result is the
        // bounding box of the rotated corners, not the original box with swapped numbers.
        var box = Box(1, 2, 3, 2, 3, 4);
        var quarterTurn = new Affine3(Point3.All(0), new Point3(0, 1, 0), new Point3(-1, 0, 0), new Point3(0, 0, 1));

        var transformed = box.Transform(quarterTurn);

        await Assert.That(transformed.IsValid).IsTrue();
        await AssertPoint(transformed.Min, -3, 1, 3);
        await AssertPoint(transformed.Max, -2, 2, 4);
    }

    [Test]
    public async Task Transform_DiagonalRotation_GrowsTheAxisAlignedBox()
    {
        // A unit cube rotated by 45° around Z: the axis-aligned box grows to √2 in plan.
        var box = Box(0, 0, 0, 1, 1, 1);
        var half = Math.Sqrt(0.5);
        var rotation = new Affine3(Point3.All(0), new Point3(half, half, 0), new Point3(-half, half, 0), new Point3(0, 0, 1));

        var transformed = box.Transform(rotation);

        await AssertPoint(transformed.Min, -half, 0, 0);
        await AssertPoint(transformed.Max, half, Math.Sqrt(2.0), 1);
    }

    [Test]
    public async Task Transform_OfEmptyBox_StaysEmpty()
    {
        await Assert.That(Bounds3.Empty.Transform(Affine3.Identity).IsEmpty).IsTrue();
    }
}
