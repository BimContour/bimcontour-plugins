using BimContour.Revit.WallByFace.Core.Parameters;
using TUnit.Assertions;
using TUnit.Assertions.Extensions;
using TUnit.Core;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>
///     The perimeter of a created linear element: <c>p = 2·a + 2·b</c> with the element length and the width
///     from the «Расчёт периметра» step, applied when the source element has no «Demo_Периметр» value.
/// </summary>
public class PerimeterCalculatorTests
{
    private const double Tolerance = 1e-9;

    [Test]
    public async Task Perimeter_Is_Twice_The_Sum_Of_The_Length_And_The_Width()
    {
        var computed = PerimeterCalculator.TryCompute(10.0, 0.25, out var perimeter);

        await Assert.That(computed).IsTrue();
        await Assert.That(Math.Abs(perimeter - 20.5)).IsLessThan(Tolerance);
    }

    [Test]
    public async Task Typical_Profile_Length_And_Width_Give_The_Expected_Perimeter()
    {
        // A profile 23.5 m long and 250 mm wide: 2·(23.5 + 0.25).
        var computed = PerimeterCalculator.TryCompute(23.5, 0.25, out var perimeter);

        await Assert.That(computed).IsTrue();
        await Assert.That(Math.Abs(perimeter - 47.5)).IsLessThan(Tolerance);
    }

    [Test]
    public async Task Zero_Length_Is_Not_A_Perimeter()
    {
        await Assert.That(PerimeterCalculator.TryCompute(0, 0.25, out _)).IsFalse();
    }

    [Test]
    public async Task Zero_Width_Is_Not_A_Perimeter()
    {
        await Assert.That(PerimeterCalculator.TryCompute(10.0, 0, out _)).IsFalse();
    }

    [Test]
    public async Task Negative_Sides_Are_Rejected()
    {
        await Assert.That(PerimeterCalculator.TryCompute(-1, 0.25, out _)).IsFalse();
        await Assert.That(PerimeterCalculator.TryCompute(10, -0.25, out _)).IsFalse();
    }

    [Test]
    public async Task Not_A_Number_Sides_Are_Rejected()
    {
        await Assert.That(PerimeterCalculator.TryCompute(double.NaN, 0.25, out _)).IsFalse();
        await Assert.That(PerimeterCalculator.TryCompute(10, double.PositiveInfinity, out _)).IsFalse();
    }

    [Test]
    public async Task The_Failed_Value_Is_Zero()
    {
        PerimeterCalculator.TryCompute(0, 0.25, out var perimeter);

        await Assert.That(perimeter).IsEqualTo(0);
    }
}
