using BimContour.Revit.LinkedElementFinder.Core.Geometry;
using BimContour.Revit.LinkedElementFinder.Core.Results;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class LinkedSearchRowTests
{
    [Test]
    public async Task IsFound_IsTrueForBothFoundStates()
    {
        await Assert.That(LinkedElementStatus.Found.IsFound()).IsTrue();
        await Assert.That(LinkedElementStatus.FoundWithoutGeometry.IsFound()).IsTrue();
    }

    [Test]
    public async Task IsFound_IsFalseForNotFoundAndError()
    {
        await Assert.That(LinkedElementStatus.NotFound.IsFound()).IsFalse();
        await Assert.That(LinkedElementStatus.Error.IsFound()).IsFalse();
    }

    [Test]
    public async Task HasBounds_IsTrueForAUsableBox()
    {
        var row = new LinkedSearchRow
        {
            Bounds = new Bounds3(new Point3(0, 0, 0), new Point3(1, 2, 3))
        };

        await Assert.That(row.HasBounds).IsTrue();
    }

    [Test]
    public async Task HasBounds_IsFalseForDefaultRow()
    {
        // A not-found or not-yet-resolved row carries an empty box: the view service must skip it.
        await Assert.That(new LinkedSearchRow().HasBounds).IsFalse();
    }

    [Test]
    public async Task HasBounds_IsFalseForADegenerateBox()
    {
        // An element without a solid still has a point box; it cannot be fitted to.
        var row = new LinkedSearchRow
        {
            Bounds = new Bounds3(new Point3(5, 5, 5), new Point3(5, 5, 5))
        };

        await Assert.That(row.HasBounds).IsFalse();
    }

    [Test]
    public async Task Row_DefaultsAreEmptyStringsAndNoBounds()
    {
        // Services build rows incrementally; an unset row must not accidentally look resolvable.
        var row = new LinkedSearchRow();

        await Assert.That(row.SourceKey).IsEqualTo(string.Empty);
        await Assert.That(row.SourceName).IsEqualTo(string.Empty);
        await Assert.That(row.ElementName).IsNull();
        await Assert.That(row.HasBounds).IsFalse();
    }
}
