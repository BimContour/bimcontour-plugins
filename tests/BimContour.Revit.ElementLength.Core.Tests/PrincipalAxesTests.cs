using BimContour.Revit.ElementLength.Core.Geometry;

namespace BimContour.Revit.ElementLength.Core.Tests;

public sealed class PrincipalAxesTests
{
    [Test]
    public async Task StraightBeam_FirstAxisAlongTheBeam()
    {
        var axes = PrincipalAxes.Compute(TestPoints.BeamAlongX(5000));

        await Assert.That(axes).IsNotNull();
        await Assert.That(Math.Abs(axes!.Axis1.Dot(new Point3(1, 0, 0)))).IsGreaterThan(0.9999);
    }

    [Test]
    public async Task StraightBeam_SpanOnFirstAxisIsTheLength()
    {
        var axes = PrincipalAxes.Compute(TestPoints.BeamAlongX(5000))!;
        var span = PrincipalAxes.ProjectionSpan(TestPoints.BeamAlongX(5000), axes.Axis1);

        await Assert.That(Math.Abs(span - 5000.0)).IsLessThan(1e-6);
    }

    [Test]
    public async Task InclinedTie45_FirstAxisIsTheSlopeDirection()
    {
        // The tie direction is (4720, 4720, 0) normalized = (0.7071, 0.7071, 0).
        var axes = PrincipalAxes.Compute(TestPoints.InclinedTie45());

        await Assert.That(axes).IsNotNull();
        var expected = new Point3(1 / Math.Sqrt(2.0), 1 / Math.Sqrt(2.0), 0);
        await Assert.That(Math.Abs(axes!.Axis1.Dot(expected))).IsGreaterThan(0.9999);
    }

    [Test]
    public async Task InclinedTie45_AxisLengthIs6675NotTheBoundingBox()
    {
        // The bounding box is 4720×4720×200; the real axis length is 4720·√2 ≈ 6675.
        var axes = PrincipalAxes.Compute(TestPoints.InclinedTie45())!;
        var length = PrincipalAxes.ProjectionSpan(TestPoints.InclinedTie45(), axes.Axis1);

        await Assert.That(Math.Abs(length - 6675.0)).IsLessThan(1.0);
    }

    [Test]
    public async Task Cube_ComputesWithoutFailure()
    {
        // All eigenvalues are equal: the first axis is unstable, the deflated matrix degenerates.
        // The computation must still produce a valid orthonormal basis.
        var axes = PrincipalAxes.Compute(TestPoints.Box(0, 0, 0, 100, 100, 100));

        await Assert.That(axes).IsNotNull();
    }

    [Test]
    public async Task Cube_AxesAreOrthonormal()
    {
        var axes = PrincipalAxes.Compute(TestPoints.Box(0, 0, 0, 100, 100, 100))!;

        await Assert.That(Math.Abs(axes.Axis1.Length - 1.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(axes.Axis2.Length - 1.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(axes.Axis3.Length - 1.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(axes.Axis1.Dot(axes.Axis2))).IsLessThan(1e-6);
        await Assert.That(Math.Abs(axes.Axis1.Dot(axes.Axis3))).IsLessThan(1e-6);
        await Assert.That(Math.Abs(axes.Axis2.Dot(axes.Axis3))).IsLessThan(1e-6);
    }

    [Test]
    public async Task FlatSquare_ComputesWithoutFailure()
    {
        // Zero dispersion outside the plane: the second axis needs the perpendicular fallback.
        var axes = PrincipalAxes.Compute(TestPoints.Box(0, 0, 0, 100, 100, 0));

        await Assert.That(axes).IsNotNull();
        await Assert.That(Math.Abs(axes!.Axis3.Dot(new Point3(0, 0, 1)))).IsGreaterThan(0.9999);
    }

    [Test]
    public async Task NoPoints_ReturnsNull()
    {
        await Assert.That(PrincipalAxes.Compute([])).IsNull();
    }

    [Test]
    public async Task SinglePoint_ReturnsNull()
    {
        await Assert.That(PrincipalAxes.Compute([new Point3(1, 2, 3)])).IsNull();
    }

    [Test]
    public async Task ZeroDispersion_ReturnsNull()
    {
        await Assert.That(PrincipalAxes.Compute([new Point3(5, 5, 5), new Point3(5, 5, 5)])).IsNull();
    }

    [Test]
    public async Task NullPoints_Throws()
    {
        await Assert.That(() => PrincipalAxes.Compute(null!)).Throws<ArgumentNullException>();
    }
}
