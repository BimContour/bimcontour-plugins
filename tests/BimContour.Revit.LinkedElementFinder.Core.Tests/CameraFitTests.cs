using BimContour.Revit.LinkedElementFinder.Core.Geometry;

namespace BimContour.Revit.LinkedElementFinder.Core.Tests;

public sealed class CameraFitTests
{
    private const double Tolerance = 1e-9;

    private static Bounds3 UnitCubeAroundOrigin() => new(new Point3(-1, -1, -1), new Point3(1, 1, 1));

    [Test]
    public async Task EmptyBounds_ReturnZeroEye()
    {
        // No usable box: the caller leaves the camera alone, so zero is the «do nothing» marker.
        var eye = CameraFit.ComputeEye(Bounds3.Empty, new Point3(1, 0, 0), new Point3(0, 0, 1), 1.25);

        await Assert.That(eye).IsEqualTo(Point3.All(0));
    }

    [Test]
    public async Task ZeroForward_ReturnsZeroEye()
    {
        var eye = CameraFit.ComputeEye(UnitCubeAroundOrigin(), Point3.All(0), new Point3(0, 0, 1), 1.25);

        await Assert.That(eye).IsEqualTo(Point3.All(0));
    }

    [Test]
    public async Task EyeIsDistanceFactorTimesDiagonalBehindTheCenter()
    {
        // Diagonal of the 2×2×2 cube is 2√3; the factor is applied to it, not to a single edge.
        var eye = CameraFit.ComputeEye(
            UnitCubeAroundOrigin(),
            new Point3(1, 0, 0),
            new Point3(0, 0, 1),
            distanceFactor: 2);

        var expectedDistance = 2 * 2 * Math.Sqrt(3.0);
        await Assert.That(Math.Abs(eye.X - -expectedDistance)).IsLessThan(Tolerance);
        await Assert.That(Math.Abs(eye.Y)).IsLessThan(Tolerance);
        await Assert.That(Math.Abs(eye.Z)).IsLessThan(Tolerance);
        await Assert.That(Math.Abs(-eye.X - UnitCubeAroundOrigin().Diagonal * 2)).IsLessThan(Tolerance);
    }

    [Test]
    public async Task ForwardIsNormalizedBeforeUse()
    {
        // A long arbitrary direction (e.g. a view direction multiplied by something) gives the same eye.
        var unit = CameraFit.ComputeEye(UnitCubeAroundOrigin(), new Point3(0, -1, 0), new Point3(1, 0, 0), 1.25);
        var scaled = CameraFit.ComputeEye(UnitCubeAroundOrigin(), new Point3(0, -10, 0), new Point3(1, 0, 0), 1.25);

        await Assert.That(scaled).IsEqualTo(unit);
    }

    [Test]
    public async Task NonPositiveDistanceFactor_FallsBackToTheDefault()
    {
        var withZero = CameraFit.ComputeEye(UnitCubeAroundOrigin(), new Point3(1, 0, 0), new Point3(0, 0, 1), 0);
        var withDefault = CameraFit.ComputeEye(UnitCubeAroundOrigin(), new Point3(1, 0, 0), new Point3(0, 0, 1), 1.25);
        var withNegative = CameraFit.ComputeEye(UnitCubeAroundOrigin(), new Point3(1, 0, 0), new Point3(0, 0, 1), -4);

        await Assert.That(withZero).IsEqualTo(withDefault);
        await Assert.That(withNegative).IsEqualTo(withDefault);
    }

    [Test]
    public async Task TinyElement_UsesMinimumCameraDistanceOfOneFoot()
    {
        // A 1 µm box would otherwise place the eye inside the element; Revit needs some distance.
        var tiny = new Bounds3(new Point3(-5e-7, -5e-7, -5e-7), new Point3(5e-7, 5e-7, 5e-7));

        var eye = CameraFit.ComputeEye(tiny, new Point3(1, 0, 0), new Point3(0, 0, 1), 1.25);

        await Assert.That(Math.Abs(eye.DistanceTo(tiny.Center) - 1.0)).IsLessThan(Tolerance);
    }

    [Test]
    public async Task UpDirection_DoesNotChangeTheEye()
    {
        var withZUp = CameraFit.ComputeEye(UnitCubeAroundOrigin(), new Point3(1, 0, 0), new Point3(0, 0, 1), 1.25);
        var withYUp = CameraFit.ComputeEye(UnitCubeAroundOrigin(), new Point3(1, 0, 0), new Point3(0, 1, 0), 1.25);

        await Assert.That(withYUp).IsEqualTo(withZUp);
    }

    [Test]
    public async Task EyeToCenterDirection_IsTheForwardDirection()
    {
        var forward = new Point3(1, 1, 0);
        var bounds = new Bounds3(new Point3(10, 20, 5), new Point3(12, 22, 7));

        var eye = CameraFit.ComputeEye(bounds, forward, new Point3(0, 0, 1), 1.25);
        var direction = (bounds.Center - eye).Normalized();
        var expected = forward.Normalized();

        // Both are unit vectors, so «same direction» is «zero distance between the tip points».
        await Assert.That(direction.DistanceTo(expected)).IsLessThan(Tolerance);
    }
}
