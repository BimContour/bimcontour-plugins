using BimContour.Revit.SmartContour.Core.Crop;
using BimContour.Revit.SmartContour.Core.Geometry;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The rectilinear crop trace: expansion, face snapping, cluster bridges, loops and short steps.</summary>
public sealed class RectilinearContourTracerTests
{
    [Test]
    public async Task Trace_NullAndEmpty_ReturnEmpty()
    {
        var nullResult = RectilinearContourTracer.Trace(null!, 0.0);
        var emptyResult = RectilinearContourTracer.Trace(Array.Empty<PlanBox>(), 0.0);

        await Assert.That(nullResult.IsEmpty).IsTrue();
        await Assert.That(emptyResult.IsEmpty).IsTrue();
    }

    [Test]
    public async Task Trace_ZeroSizeBox_IsEmpty()
    {
        var result = RectilinearContourTracer.Trace(Boxes((5, 5, 5, 5)), 0.0);

        await Assert.That(result.IsEmpty).IsTrue();
    }

    [Test]
    public async Task Trace_SingleBox_FourCornersAtExtent()
    {
        var result = RectilinearContourTracer.Trace(Boxes((0, 0, 10, 10)), 0.0);

        await Assert.That(result.Points.Count).IsEqualTo(4);
        await Assert.That(result.Bounds.MinX).IsEqualTo(0.0);
        await Assert.That(result.Bounds.MinY).IsEqualTo(0.0);
        await Assert.That(result.Bounds.MaxX).IsEqualTo(10.0);
        await Assert.That(result.Bounds.MaxY).IsEqualTo(10.0);
    }

    [Test]
    public async Task Trace_Padding_ExpandsExtentEachSide()
    {
        var result = RectilinearContourTracer.Trace(Boxes((0, 0, 10, 10)), 1.0);

        await Assert.That(result.Points.Count).IsEqualTo(4);
        await Assert.That(result.Bounds.MinX).IsEqualTo(-1.0);
        await Assert.That(result.Bounds.MaxX).IsEqualTo(11.0);
        await Assert.That(result.Bounds.MinY).IsEqualTo(-1.0);
        await Assert.That(result.Bounds.MaxY).IsEqualTo(11.0);
    }

    [Test]
    public async Task Trace_TwoOverlappingBoxes_LShapeHasEightCorners()
    {
        var result = RectilinearContourTracer.Trace(Boxes((0, 0, 10, 10), (5, 5, 15, 15)), 0.0);

        await Assert.That(result.Points.Count).IsEqualTo(8);
        await Assert.That(result.Bounds.MinX).IsEqualTo(0.0);
        await Assert.That(result.Bounds.MaxX).IsEqualTo(15.0);
        await Assert.That(result.Bounds.MaxY).IsEqualTo(15.0);
    }

    [Test]
    public async Task Trace_TwoDisjointBoxes_AreConnectedTightly()
    {
        var result = RectilinearContourTracer.Trace(Boxes((0, 0, 10, 10), (100, 100, 110, 105)), 0.0);

        await Assert.That(result.Points.Count).IsGreaterThan(4);
        await Assert.That(result.Bounds.MaxX).IsEqualTo(110.0);
        await Assert.That(result.Bounds.MaxY).IsEqualTo(105.0);
        await Assert.That(result.Area).IsLessThan(result.Bounds.Width * result.Bounds.Height);
    }

    [Test]
    public async Task Trace_DetachedCluster_IsIncludedInContour()
    {
        var result = RectilinearContourTracer.Trace(Boxes((0, 0, 50, 50), (200, 0, 205, 5)), 0.0);

        await Assert.That(result.Bounds.MaxX).IsEqualTo(205.0);
        await Assert.That(result.Points.Count).IsGreaterThan(4);
    }

    [Test]
    public async Task Trace_BoxInsideLarger_StaysTight()
    {
        var result = RectilinearContourTracer.Trace(Boxes((0, 0, 100, 100), (40, 40, 60, 60)), 0.0);

        await Assert.That(result.Points.Count).IsEqualTo(4);
        await Assert.That(result.Bounds.MaxX).IsEqualTo(100.0);
    }

    [Test]
    public async Task Trace_LargerPadding_GrowsGabaritStrictly()
    {
        var boxes = Boxes((0, 0, 10, 10), (5, 5, 15, 15), (20, 0, 25, 5));

        var zero = RectilinearContourTracer.Trace(boxes, 0.0);
        var padded = RectilinearContourTracer.Trace(boxes, 1.0);

        await Assert.That(padded.Bounds.Width).IsGreaterThan(zero.Bounds.Width);
        await Assert.That(padded.Bounds.Height).IsGreaterThan(zero.Bounds.Height);
    }

    [Test]
    public async Task Trace_GapWithinMergeTolerance_BecomesRectangle()
    {
        var boxes = Boxes((0, 0, 10, 10), (11, 0, 20, 10));

        var withoutMerge = RectilinearContourTracer.Trace(boxes, 0.0);
        var merged = RectilinearContourTracer.Trace(boxes, 0.0, mergeToleranceFt: 2.0);

        await Assert.That(withoutMerge.Points.Count).IsGreaterThan(4);
        await Assert.That(merged.Points.Count).IsEqualTo(4);
        await Assert.That(merged.Bounds.MinX).IsEqualTo(0.0);
        await Assert.That(merged.Bounds.MaxX).IsEqualTo(20.0);
    }

    [Test]
    public async Task Trace_ShortStep_IsStraightenedByMergeTolerance()
    {
        var boxes = Boxes((0, 0, 10, 10), (0, 10, 10.4, 20));

        var jagged = RectilinearContourTracer.Trace(boxes, 0.0);
        var smooth = RectilinearContourTracer.Trace(boxes, 0.0, mergeToleranceFt: 1.0);

        await Assert.That(jagged.Points.Count).IsGreaterThan(4);
        await Assert.That(smooth.Points.Count).IsEqualTo(4);
    }

    [Test]
    public async Task Trace_ThinBoxNarrowerThanTolerance_IsNotCollapsed()
    {
        var result = RectilinearContourTracer.Trace(Boxes((0, 0, 0.3, 10)), 0.0, mergeToleranceFt: 1.0);

        await Assert.That(result.Points.Count).IsEqualTo(4);
        await Assert.That(result.Bounds.Width).IsGreaterThan(0.0);
    }

    [Test]
    public async Task Trace_ShortStep_CleanedByMinEdge()
    {
        var boxes = Boxes((0, 0, 10, 10), (10, 9.7, 10.3, 10));

        var withStep = RectilinearContourTracer.Trace(boxes, 0.0, mergeToleranceFt: 1.0);
        var cleaned = RectilinearContourTracer.Trace(boxes, 0.0, mergeToleranceFt: 1.0, minEdgeFt: 1.0);

        await Assert.That(withStep.Points.Count).IsGreaterThan(4);
        await Assert.That(cleaned.Points.Count).IsEqualTo(4);
        await Assert.That(MinimumEdge(cleaned.Points)).IsGreaterThanOrEqualTo(1.0);
    }

    [Test]
    public async Task Trace_MinEdgeZero_KeepsStep()
    {
        var boxes = Boxes((0, 0, 10, 10), (10, 9.7, 10.3, 10));

        var result = RectilinearContourTracer.Trace(boxes, 0.0, mergeToleranceFt: 1.0, minEdgeFt: 0.0);

        await Assert.That(result.Points.Count).IsGreaterThan(4);
    }

    private static List<PlanBox> Boxes(params (double MinX, double MinY, double MaxX, double MaxY)[] boxes) =>
        boxes.Select(box => new PlanBox(box.MinX, box.MinY, box.MaxX, box.MaxY)).ToList();

    private static double MinimumEdge(IReadOnlyList<PlanPoint> points)
    {
        var minimum = double.MaxValue;
        for (var index = 0; index < points.Count; index++)
            minimum = Math.Min(minimum, points[index].DistanceTo(points[(index + 1) % points.Count]));
        return minimum;
    }
}
