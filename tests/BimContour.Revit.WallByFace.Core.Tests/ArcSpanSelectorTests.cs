using BimContour.Revit.WallByFace.Core.Faces;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The covering-arc math: one arc over the bottom edges of a group of curved faces, so the whole
///     group becomes one curved wall.
/// </summary>
public class ArcSpanSelectorTests
{
    private const double Tolerance = 1e-9;

    [Test]
    public async Task Single_Counter_Clockwise_Arc_Gives_Its_Own_Span()
    {
        var covered = ArcSpanSelector.TryCover(new[] { new ArcSegment(0.0, Math.PI / 4, Math.PI / 2) }, out var span);

        await Assert.That(covered).IsTrue();
        await AssertAnglesAsync(span, 0.0, Math.PI / 2);
        await Assert.That(span.CounterClockwise).IsTrue();
    }

    [Test]
    public async Task Single_Clockwise_Arc_Gives_A_Mirrored_Span()
    {
        var covered = ArcSpanSelector.TryCover(new[] { new ArcSegment(0.0, -Math.PI / 4, -Math.PI / 2) }, out var span);

        await Assert.That(covered).IsTrue();
        await AssertAnglesAsync(span, 0.0, Math.PI / 2);
        await Assert.That(span.CounterClockwise).IsFalse();
    }

    [Test]
    public async Task Arc_Longer_Than_Half_A_Turn_Keeps_Its_End()
    {
        var covered = ArcSpanSelector.TryCover(new[] { new ArcSegment(0.0, 2.0, 4.0) }, out var span);

        await Assert.That(covered).IsTrue();
        await AssertAnglesAsync(span, 0.0, 4.0);
        await Assert.That(span.CounterClockwise).IsTrue();
    }

    [Test]
    public async Task Adjacent_Arcs_Of_The_Same_Direction_Share_One_Span()
    {
        var covered = ArcSpanSelector.TryCover(
            new[] { new ArcSegment(0.0, Math.PI / 8, Math.PI / 4), new ArcSegment(Math.PI / 4, 3 * Math.PI / 8, Math.PI / 2) },
            out var span);

        await Assert.That(covered).IsTrue();
        await AssertAnglesAsync(span, 0.0, Math.PI / 2);
        await Assert.That(span.CounterClockwise).IsTrue();
    }

    [Test]
    public async Task Gap_Between_Arcs_Is_Covered_By_One_Span()
    {
        var covered = ArcSpanSelector.TryCover(
            new[] { new ArcSegment(0.0, 0.15, 0.3), new ArcSegment(0.5, 0.65, 0.8) },
            out var span);

        await Assert.That(covered).IsTrue();
        await AssertAnglesAsync(span, 0.0, 0.8);
        await Assert.That(span.CounterClockwise).IsTrue();
    }

    [Test]
    public async Task Span_Wraps_Through_The_Zero_Angle()
    {
        // The second arc starts 0.1 rad past the zero angle, so the covering arc runs to 2π + 0.4.
        var covered = ArcSpanSelector.TryCover(
            new[] { new ArcSegment(5.9, 6.1, 6.2), new ArcSegment(0.1, 0.2, 0.4) },
            out var span);

        await Assert.That(covered).IsTrue();
        await AssertAnglesAsync(span, 5.9, 2 * Math.PI + 0.4);
        await Assert.That(span.CounterClockwise).IsTrue();
    }

    [Test]
    public async Task Adjacent_Clockwise_Arcs_Share_A_Mirrored_Span()
    {
        var covered = ArcSpanSelector.TryCover(
            new[] { new ArcSegment(0.0, -Math.PI / 8, -Math.PI / 4), new ArcSegment(-Math.PI / 4, -3 * Math.PI / 8, -Math.PI / 2) },
            out var span);

        await Assert.That(covered).IsTrue();
        await AssertAnglesAsync(span, 0.0, Math.PI / 2);
        await Assert.That(span.CounterClockwise).IsFalse();
    }

    [Test]
    public async Task Opposite_Directions_Within_The_Same_Range_Are_Rejected()
    {
        // Both segments end where they start, but the sweep midpoint tells the directions apart.
        var covered = ArcSpanSelector.TryCover(
            new[] { new ArcSegment(0.0, Math.PI / 4, Math.PI / 2), new ArcSegment(0.0, -Math.PI / 4, -Math.PI / 2) },
            out _);

        await Assert.That(covered).IsFalse();
    }

    [Test]
    public async Task Opposite_Directions_Are_Rejected()
    {
        var covered = ArcSpanSelector.TryCover(
            new[] { new ArcSegment(0.0, Math.PI / 4, Math.PI / 2), new ArcSegment(Math.PI, 3 * Math.PI / 4, Math.PI / 2) },
            out _);

        await Assert.That(covered).IsFalse();
    }

    [Test]
    public async Task Full_Circle_Segment_Is_Rejected()
    {
        var covered = ArcSpanSelector.TryCover(new[] { new ArcSegment(0.0, Math.PI, 2 * Math.PI) }, out _);

        await Assert.That(covered).IsFalse();
    }

    [Test]
    public async Task Two_Half_Arcs_That_Cover_The_Full_Circle_Are_Rejected()
    {
        var covered = ArcSpanSelector.TryCover(
            new[] { new ArcSegment(0.0, Math.PI / 2, Math.PI), new ArcSegment(Math.PI, 3 * Math.PI / 2, 2 * Math.PI) },
            out _);

        await Assert.That(covered).IsFalse();
    }

    [Test]
    public async Task Degenerate_Segments_Are_Rejected()
    {
        var sameAngles = ArcSpanSelector.TryCover(new[] { new ArcSegment(0.5, 0.5, 0.5) }, out _);
        var sameStartAndMiddle = ArcSpanSelector.TryCover(new[] { new ArcSegment(0.5, 0.5, 1.0) }, out _);

        await Assert.That(sameAngles).IsFalse();
        await Assert.That(sameStartAndMiddle).IsFalse();
    }

    [Test]
    public async Task Empty_Segment_List_Is_Rejected()
    {
        var covered = ArcSpanSelector.TryCover(Array.Empty<ArcSegment>(), out _);

        await Assert.That(covered).IsFalse();
    }

    [Test]
    public async Task Null_Segment_List_Throws()
    {
        await Assert.That(() =>
        {
            ArcSpanSelector.TryCover(null!, out _);
        }).Throws<ArgumentNullException>();
    }

    private static async Task AssertAnglesAsync(ArcSpan span, double expectedStartAngleRadians, double expectedEndAngleRadians)
    {
        await Assert.That(span.StartAngleRadians).IsEqualTo(expectedStartAngleRadians).Within(Tolerance);
        await Assert.That(span.EndAngleRadians).IsEqualTo(expectedEndAngleRadians).Within(Tolerance);
    }
}
