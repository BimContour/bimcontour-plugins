using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

/// <summary>
///     The snapshot the Revit layer hands to the detector: the category is part of it because the
///     geometric rule only compares elements of one category.
/// </summary>
public sealed class ElementSnapshotTests
{
    [Test]
    public async Task CategoryFields_AreExposedAsGiven()
    {
        var snapshot = TestData.Element(
            42,
            TestData.ElementBox(0),
            categoryId: -2001320,
            categoryName: "Несущие каркасы");

        await Assert.That(snapshot.CategoryId).IsEqualTo(-2001320L);
        await Assert.That(snapshot.CategoryName).IsEqualTo("Несущие каркасы");
    }

    [Test]
    public async Task CategoryFields_HaveTheTestDataDefaults()
    {
        var snapshot = TestData.Element(1, TestData.ElementBox(0));

        await Assert.That(snapshot.CategoryId).IsEqualTo(TestData.DefaultCategoryId);
        await Assert.That(snapshot.CategoryName).IsEqualTo(TestData.DefaultCategoryName);
    }

    [Test]
    public async Task HasGeometry_ReflectsTheBox()
    {
        await Assert.That(TestData.Element(1, Bounds3.Empty).HasGeometry).IsFalse();
        await Assert.That(TestData.Element(2, TestData.ElementBox()).HasGeometry).IsTrue();
    }

    [Test]
    public async Task ClassificationCode_IsStoredTrimmed()
    {
        var snapshot = TestData.Element(1, TestData.ElementBox(0), classificationCode: "  12.03 ");

        await Assert.That(snapshot.ClassificationCode).IsEqualTo("12.03");
    }
}
