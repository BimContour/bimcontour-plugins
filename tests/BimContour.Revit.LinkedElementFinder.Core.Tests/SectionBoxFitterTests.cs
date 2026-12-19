using BimContour.Revit.LinkedElementFinder.Core.Geometry;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class SectionBoxFitterTests
{
    private const double Tolerance = 1e-9;

    private static Bounds3 Box(double minX, double minY, double minZ, double maxX, double maxY, double maxZ) =>
        new(new Point3(minX, minY, minZ), new Point3(maxX, maxY, maxZ));

    [Test]
    public async Task Fit_AddsPaddingOnEverySide()
    {
        var element = Box(0, 0, 0, 10, 10, 10);

        var fitted = SectionBoxFitter.Fit(element, padding: 1, minimumExtent: 0);

        await Assert.That(fitted.Min).IsEqualTo(new Point3(-1, -1, -1));
        await Assert.That(fitted.Max).IsEqualTo(new Point3(11, 11, 11));
    }

    [Test]
    public async Task Fit_AppliesMinimumExtentAfterPadding()
    {
        // A point-like element (a MEP connector): padding makes a 1 ft box, the minimum extent grows
        // it to 2 ft around the same centre.
        var point = new Bounds3(new Point3(5, 5, 5), new Point3(5, 5, 5));

        var fitted = SectionBoxFitter.Fit(point, padding: 0.5, minimumExtent: 2);

        await Assert.That(fitted.Size).IsEqualTo(Point3.All(2));
        await Assert.That(fitted.Center).IsEqualTo(new Point3(5, 5, 5));
    }

    [Test]
    public async Task Fit_DoesNotShrinkABoxLargerThanTheMinimumExtent()
    {
        var element = Box(0, 0, 0, 10, 10, 10);

        var fitted = SectionBoxFitter.Fit(element, padding: 0, minimumExtent: 2);

        await Assert.That(fitted).IsEqualTo(element);
    }

    [Test]
    public async Task Fit_NegativePadding_DoesNotShrinkTheBox()
    {
        // A user-entered negative padding must not cut the element out of the view.
        var element = Box(0, 0, 0, 10, 10, 10);

        var fitted = SectionBoxFitter.Fit(element, padding: -3, minimumExtent: 0);

        await Assert.That(fitted).IsEqualTo(element);
    }

    [Test]
    public async Task Fit_EmptyBox_StaysEmpty()
    {
        await Assert.That(SectionBoxFitter.Fit(Bounds3.Empty, padding: 1, minimumExtent: 2).IsEmpty).IsTrue();
    }

    [Test]
    public async Task Union_ReturnsTheSmallestBoxContainingAllInputs()
    {
        Bounds3[] boxes =
        [
            Box(0, 0, 0, 1, 1, 1),
            Box(2, -2, 0.5, 4, 3, 2),
            Box(-1, 0, 0, 0, 1, 5)
        ];

        var union = SectionBoxFitter.Union(boxes);

        await Assert.That(union.Min).IsEqualTo(new Point3(-1, -2, 0));
        await Assert.That(union.Max).IsEqualTo(new Point3(4, 3, 5));
    }

    [Test]
    public async Task Union_SkipsEmptyInputs()
    {
        var union = SectionBoxFitter.Union([Bounds3.Empty, Box(0, 0, 0, 1, 1, 1), Bounds3.Empty]);

        await Assert.That(union.Min).IsEqualTo(new Point3(0, 0, 0));
        await Assert.That(union.Max).IsEqualTo(new Point3(1, 1, 1));
    }

    [Test]
    public async Task Union_WithoutUsableBoxes_ReturnsEmpty()
    {
        await Assert.That(SectionBoxFitter.Union([]).IsEmpty).IsTrue();
        await Assert.That(SectionBoxFitter.Union([Bounds3.Empty, Bounds3.Empty]).IsEmpty).IsTrue();
    }

    [Test]
    public async Task Union_OfOneBox_ReturnsThatBox()
    {
        var box = Box(0, 0, 0, 1, 1, 1);

        await Assert.That(SectionBoxFitter.Union([box])).IsEqualTo(box);
    }

    [Test]
    public async Task FitOfUnion_KeepsPaddingAndMinimumExtent()
    {
        // The real pipeline: union the found elements' boxes, then fit the section box.
        var union = SectionBoxFitter.Union([Box(0, 0, 0, 1, 1, 1), Box(3, 0, 0, 4, 1, 1)]);

        var fitted = SectionBoxFitter.Fit(union, padding: 0.5, minimumExtent: 2);

        await Assert.That(Math.Abs(fitted.Min.X - (-0.5))).IsLessThan(Tolerance);
        await Assert.That(Math.Abs(fitted.Max.X - 4.5)).IsLessThan(Tolerance);
        await Assert.That(fitted.Size).IsEqualTo(new Point3(5, 2, 2));
    }
}
