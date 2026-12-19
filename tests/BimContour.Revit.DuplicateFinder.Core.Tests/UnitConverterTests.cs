using BimContour.Revit.DuplicateFinder.Core.Detection;
using BimContour.Revit.DuplicateFinder.Core.Units;

namespace BimContour.Revit.DuplicateFinder.Core.Tests;

public sealed class UnitConverterTests
{
    [Test]
    public async Task FeetPerMillimeter_IsOneFootIn304Point8Millimetres()
    {
        await Assert.That(Math.Abs(UnitConverter.FeetPerMillimeter - 1.0 / 304.8)).IsLessThan(1e-15);
    }

    [Test]
    public async Task MillimetersToFeet_304Point8Millimetres_IsOneFoot()
    {
        await Assert.That(Math.Abs(UnitConverter.MillimetersToFeet(304.8) - 1.0)).IsLessThan(1e-12);
    }

    [Test]
    public async Task FeetToMillimeters_OneFoot_Is304Point8Millimetres()
    {
        await Assert.That(Math.Abs(UnitConverter.FeetToMillimeters(1.0) - 304.8)).IsLessThan(1e-9);
    }

    [Test]
    public async Task RoundTrip_FeetToMillimetresAndBack_KeepsTheValue()
    {
        foreach (var millimetres in new[] { 1.0, 20.0, 125.5, 1000.0, 12_345.678 })
        {
            var roundTripped = UnitConverter.FeetToMillimeters(UnitConverter.MillimetersToFeet(millimetres));

            await Assert.That(Math.Abs(roundTripped - millimetres)).IsLessThan(1e-9);
        }
    }

    [Test]
    public async Task ZeroAndNegativeValues_PassThroughUnchanged()
    {
        // The converter is a plain scale factor: it must not clamp input or change its sign.
        await Assert.That(UnitConverter.MillimetersToFeet(0)).IsEqualTo(0.0);
        await Assert.That(UnitConverter.FeetToMillimeters(0)).IsEqualTo(0.0);
        await Assert.That(UnitConverter.MillimetersToFeet(-20)).IsLessThan(0.0);
        await Assert.That(UnitConverter.FeetToMillimeters(-1)).IsLessThan(0.0);
        await Assert.That(Math.Abs(UnitConverter.MillimetersToFeet(-20) + UnitConverter.MillimetersToFeet(20))).IsLessThan(1e-15);
    }

    [Test]
    public async Task DuplicateDetectionOptions_Defaults_AreTwentyMillimetresAndSameHostWallOnly()
    {
        // The spec fixes both defaults: «Допуск, мм» starts at 20 and the host-wall checkbox is on.
        var options = new DuplicateDetectionOptions();

        await Assert.That(Math.Abs(options.Tolerance - UnitConverter.MillimetersToFeet(20))).IsLessThan(1e-15);
        await Assert.That(options.SameHostWallOnly).IsTrue();
        await Assert.That(options.PreferFilledCodeAsPrimary).IsTrue();
    }
}
