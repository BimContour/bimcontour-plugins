using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

public sealed class BoxComparerTests
{
    // Exactly representable (2^-5 ft = 9.525 mm): the «at tolerance» case then compares two identical
    // doubles, so no rounding can turn «at» into «just over».
    private const double Tolerance = 0.03125;

    private const double Epsilon = 1e-9;

    private static BoxMatch CompareShifted(double shift) => BoxComparer.Compare(
        TestData.Box(0.5, 0.5, 0.5, 1, 1, 1),
        TestData.Box(0.5 + shift, 0.5, 0.5, 1, 1, 1),
        Tolerance);

    private static BoxMatch CompareSized(double sizeDelta) => BoxComparer.Compare(
        TestData.Box(0.5, 0.5, 0.5, 1, 1, 1),
        TestData.Box(0.5, 0.5, 0.5, 1 + sizeDelta, 1, 1),
        Tolerance);

    private static async Task AssertClose(double actual, double expected)
    {
        await Assert.That(Math.Abs(actual - expected)).IsLessThan(Epsilon);
    }

    [Test]
    public async Task IdenticalBoxes_Match_WithNoDeviationsAndFullOverlap()
    {
        var box = TestData.Box(10, 20, 5, TestData.ElementWidth, TestData.ElementThickness, TestData.ElementHeight);

        var match = BoxComparer.Compare(box, box, TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsTrue();
        await AssertClose(match.CenterDeviation, 0);
        await AssertClose(match.SizeDeviation, 0);
        await AssertClose(match.OverlapRatio, 1);
    }

    [Test]
    public async Task CenterShift_JustUnderTolerance_Matches()
    {
        var match = CompareShifted(0.031);

        await Assert.That(match.IsMatch).IsTrue();
        await Assert.That(match.CenterDeviation).IsLessThan(Tolerance);
        await AssertClose(match.CenterDeviation, 0.031);
    }

    [Test]
    public async Task CenterShift_ExactlyAtTolerance_Matches()
    {
        // The spec's condition is |Δcenter| <= tolerance, so the boundary itself is a duplicate.
        var match = CompareShifted(Tolerance);

        await Assert.That(match.IsMatch).IsTrue();
        await AssertClose(match.CenterDeviation, Tolerance);
    }

    [Test]
    public async Task CenterShift_JustOverTolerance_DoesNotMatch()
    {
        var match = CompareShifted(0.0315);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(match.CenterDeviation).IsGreaterThan(Tolerance);
    }

    [Test]
    public async Task SizeDifference_JustUnderTolerance_Matches()
    {
        var match = CompareSized(0.031);

        await Assert.That(match.IsMatch).IsTrue();
        await Assert.That(match.SizeDeviation).IsLessThan(Tolerance);
        await AssertClose(match.SizeDeviation, 0.031);
    }

    [Test]
    public async Task SizeDifference_JustOverTolerance_DoesNotMatch()
    {
        var match = CompareSized(0.0315);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(match.SizeDeviation).IsGreaterThan(Tolerance);
    }

    [Test]
    public async Task EqualSizes_FarApart_DoNotMatch()
    {
        var match = BoxComparer.Compare(TestData.ElementBox(0), TestData.ElementBox(10), TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsFalse();
        await AssertClose(match.CenterDeviation, 10);
        await AssertClose(match.SizeDeviation, 0);
    }

    [Test]
    public async Task QuarterTurnedElement_SwappedWidthAndThickness_Matches()
    {
        // An element turned by 90° around the vertical axis: the box reports width and thickness swapped.
        var original = TestData.ElementBox(0);
        var rotated = TestData.Box(0, 0, 0, TestData.ElementThickness, TestData.ElementWidth, TestData.ElementHeight);

        var match = BoxComparer.Compare(original, rotated, TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsTrue();
        await AssertClose(match.CenterDeviation, 0);
        await AssertClose(match.SizeDeviation, 0);
    }

    [Test]
    public async Task NonSquareBoxes_MatchOnlyThroughTheSwappedSizePermutation()
    {
        // The identity permutation misses by 2.5 ft per horizontal axis; only x↔y makes the sizes equal.
        var element = TestData.ElementBox(0);
        var turned = TestData.Box(0, 0, 0, 0.5, 3, 7);

        var match = BoxComparer.Compare(element, turned, TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsTrue();
        await AssertClose(match.SizeDeviation, 0);
        await Assert.That(match.SizeDeviation).IsLessThan(2.5);
    }

    [Test]
    public async Task Centers_AreNotPermuted_NarrowBoxesAtDifferentXAndYPositions_DoNotMatch()
    {
        // Same size, but one box stands at (0.1, 0.5) and the other at (0.5, 0.1): if the centres were
        // permuted together with the sizes the pair would coincide. A duplicate stands in one place.
        var first = TestData.Box(0.1, 0.5, 1.0, 0.2, 1.0, 2.0);
        var second = TestData.Box(0.5, 0.1, 1.0, 0.2, 1.0, 2.0);

        var match = BoxComparer.Compare(first, second, 0.05);

        await Assert.That(match.IsMatch).IsFalse();
        await AssertClose(match.CenterDeviation, 0.4);
        await AssertClose(match.SizeDeviation, 0);
    }

    [Test]
    public async Task Centers_AreNotPermuted_EvenWhenTheSizePermutationsBothFit()
    {
        var first = TestData.Box(0.2, 5.0, 1.0, 0.2, 1.0, 2.0);
        var second = TestData.Box(5.0, 0.2, 1.0, 0.2, 1.0, 2.0);

        var match = BoxComparer.Compare(first, second, 1.0);

        await Assert.That(match.IsMatch).IsFalse();
        await Assert.That(match.CenterDeviation).IsGreaterThan(1.0);
    }

    [Test]
    public async Task EmptyBox_NeverMatches()
    {
        var box = TestData.ElementBox(0);

        await Assert.That(BoxComparer.Compare(Bounds3.Empty, box, TestData.Tolerance20Mm).IsMatch).IsFalse();
        await Assert.That(BoxComparer.Compare(box, Bounds3.Empty, TestData.Tolerance20Mm).IsMatch).IsFalse();
        await Assert.That(BoxComparer.Compare(Bounds3.Empty, Bounds3.Empty, TestData.Tolerance20Mm).IsMatch).IsFalse();
        await AssertClose(BoxComparer.Compare(Bounds3.Empty, box, TestData.Tolerance20Mm).OverlapRatio, 0);
    }

    [Test]
    public async Task NegativeTolerance_BehavesAsZero()
    {
        var element = TestData.ElementBox(0);
        var copy = TestData.ElementBox(0);
        var shifted = TestData.ElementBox(1e-6);

        await Assert.That(BoxComparer.Compare(element, copy, -5).IsMatch).IsTrue();
        await Assert.That(BoxComparer.Compare(element, shifted, -5).IsMatch).IsFalse();
    }

    [Test]
    public async Task ZeroTolerance_OnlyExactCoincidenceMatches()
    {
        var element = TestData.ElementBox(0);
        var copy = TestData.ElementBox(0);
        var shiftedByTiny = TestData.ElementBox(1e-6);
        var slightlyBigger = TestData.Box(
            0, 0, 0, TestData.ElementWidth + 1e-6, TestData.ElementThickness, TestData.ElementHeight);

        await Assert.That(BoxComparer.Compare(element, copy, 0).IsMatch).IsTrue();
        await Assert.That(BoxComparer.Compare(element, shiftedByTiny, 0).IsMatch).IsFalse();
        await Assert.That(BoxComparer.Compare(element, slightlyBigger, 0).IsMatch).IsFalse();
    }

    [Test]
    public async Task OverlapRatio_HalfShiftedCube_IsHalf()
    {
        // A unit cube shifted by half its extent overlaps by 0.5 × 1 × 1 of the smaller (unit) box.
        var first = TestData.Box(0.5, 0.5, 0.5, 1, 1, 1);
        var second = TestData.Box(1.0, 0.5, 0.5, 1, 1, 1);

        var match = BoxComparer.Compare(first, second, TestData.Tolerance20Mm);

        await AssertClose(match.OverlapRatio, 0.5);
    }

    [Test]
    public async Task OverlapRatio_WhenOneBoxContainsTheOther_IsFull()
    {
        var outer = TestData.Box(0.5, 0.5, 0.5, 2, 2, 2);
        var inner = TestData.Box(0.5, 0.5, 0.5, 1, 1, 1);

        var match = BoxComparer.Compare(outer, inner, TestData.Tolerance20Mm);

        await AssertClose(match.OverlapRatio, 1);
    }

    [Test]
    public async Task OverlapRatio_OfDisjointBoxes_IsZero()
    {
        var first = TestData.Box(0.5, 0.5, 0.5, 1, 1, 1);
        var second = TestData.Box(5.5, 0.5, 0.5, 1, 1, 1);

        var match = BoxComparer.Compare(first, second, TestData.Tolerance20Mm);

        await AssertClose(match.OverlapRatio, 0);
        await Assert.That(match.IsMatch).IsFalse();
    }

    [Test]
    public async Task OverlapRatio_IsMeasuredOnTheOriginalBoxes_NotOnTheSwappedPermutation()
    {
        // A turned element matches through the size swap, but the boxes themselves only share the
        // 0.5 × 0.5 × 7 ft core — 1.75 ft³ of the smaller 10.5 ft³ box, not 100 %.
        var element = TestData.ElementBox(0);
        var turned = TestData.Box(0, 0, 0, 0.5, 3, 7);

        var match = BoxComparer.Compare(element, turned, TestData.Tolerance20Mm);

        await Assert.That(match.IsMatch).IsTrue();
        await AssertClose(match.OverlapRatio, 1.75 / 10.5);
        await Assert.That(match.OverlapRatio).IsLessThan(1.0);
    }
}
