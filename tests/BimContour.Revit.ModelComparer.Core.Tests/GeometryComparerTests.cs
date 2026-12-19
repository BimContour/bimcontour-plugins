using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     The geometry dimension of a matched pair, independently of the classification code: the
///     bounds tolerance, the relative volume tolerance and the missing-fingerprint states.
/// </summary>
public sealed class GeometryComparerTests
{
    [Test]
    public async Task SameFingerprint_IsEqual()
    {
        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), TestData.Geometry()))
            .IsEqualTo(GeometryState.Equal);
    }

    [Test]
    public async Task BoundsWithinTheTolerance_AreEqual()
    {
        var moved = TestData.Geometry(minX: 0.9, maxX: 1000.9);

        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), moved))
            .IsEqualTo(GeometryState.Equal);
    }

    [Test]
    public async Task BoundsBeyondTheTolerance_AreChanged()
    {
        var moved = TestData.Geometry(minX: 1.1, maxX: 1001.1);

        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), moved))
            .IsEqualTo(GeometryState.Changed);
    }

    [Test]
    public async Task ExplicitTolerance_IsAppliedToTheBounds()
    {
        var moved = TestData.Geometry(minX: 5, maxX: 1005);

        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), moved, toleranceMillimeters: 5))
            .IsEqualTo(GeometryState.Equal);
        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), moved, toleranceMillimeters: 4))
            .IsEqualTo(GeometryState.Changed);
    }

    [Test]
    public async Task VolumeDifferenceWithinTheRelativeTolerance_IsEqual()
    {
        var reshaped = TestData.Geometry(volume: 1.0009);

        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), reshaped))
            .IsEqualTo(GeometryState.Equal);
    }

    [Test]
    public async Task VolumeDifferenceBeyondTheRelativeTolerance_IsChanged()
    {
        // The bounds stay identical, so only the volume can report the reshape: an opening or a cut.
        var reshaped = TestData.Geometry(volume: 0.95);

        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), reshaped))
            .IsEqualTo(GeometryState.Changed);
    }

    [Test]
    public async Task GeometryThatAppearedOrDisappeared_IsChanged()
    {
        await Assert.That(GeometryComparer.Compare(ElementGeometry.None, TestData.Geometry()))
            .IsEqualTo(GeometryState.Changed);
        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), ElementGeometry.None))
            .IsEqualTo(GeometryState.Changed);
    }

    [Test]
    public async Task TwoElementsWithoutGeometry_AreEqual()
    {
        await Assert.That(GeometryComparer.Compare(ElementGeometry.None, ElementGeometry.None))
            .IsEqualTo(GeometryState.Equal);
    }

    [Test]
    public async Task MissingFingerprint_IsUnavailable()
    {
        await Assert.That(GeometryComparer.Compare(null, TestData.Geometry()))
            .IsEqualTo(GeometryState.Unavailable);
        await Assert.That(GeometryComparer.Compare(TestData.Geometry(), null))
            .IsEqualTo(GeometryState.Unavailable);
        await Assert.That(GeometryComparer.Compare(null, null))
            .IsEqualTo(GeometryState.Unavailable);
    }
}
