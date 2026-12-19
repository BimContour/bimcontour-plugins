using BimContour.Revit.ElementLength.Core.Geometry;
using BimContour.Revit.ElementLength.Core.Sections;

namespace BimContour.Revit.ElementLength.Core.Tests;

public sealed class SectionSignatureTests
{
    /// <summary>An SHS200x10 tube 1000 mm long: outer box 200×200, inner 180×180, area 7600 mm².</summary>
    private static Point3[] Shs200x10Points() =>
        TestPoints.Box(0, 0, 0, 200, 200, 1000)
            .Concat(TestPoints.Box(10, 10, 10, 190, 190, 990))
            .ToArray();

    /// <summary>A P300x200x8 tube 1500 mm long: outer box 300×200, inner 284×184, area 7744 mm².</summary>
    private static Point3[] P300x200x8Points() =>
        TestPoints.Box(0, 0, 0, 300, 200, 1500)
            .Concat(TestPoints.Box(8, 8, 8, 292, 192, 1492))
            .ToArray();

    [Test]
    public async Task Shs200x10_WidthHeightAndArea()
    {
        // The theoretical area 200² − 180² = 7600 mm² was validated on the reference model.
        var signature = SectionSignature.From(1, Shs200x10Points(), 7_600_000.0);

        await Assert.That(signature).IsNotNull();
        await Assert.That(Math.Abs(signature!.WidthMm - 200.0)).IsLessThan(0.01);
        await Assert.That(Math.Abs(signature.HeightMm - 200.0)).IsLessThan(0.01);
        await Assert.That(Math.Abs(signature.AreaMm2 - 7600.0)).IsLessThan(0.01);
        await Assert.That(Math.Abs(signature.VolumeMm3 - 7_600_000.0)).IsLessThan(1e-6);
        await Assert.That(Math.Abs(signature.LengthMm - 1000.0)).IsLessThan(0.01);
    }

    [Test]
    public async Task P300x200x8_WidthHeightAndArea()
    {
        // The theoretical area 300·200 − 284·184 = 7744 mm² was validated on the reference model.
        var volume = (300.0 * 200.0 - 284.0 * 184.0) * 1500.0;
        var signature = SectionSignature.From(2, P300x200x8Points(), volume);

        await Assert.That(signature).IsNotNull();
        await Assert.That(Math.Abs(signature!.WidthMm - 300.0)).IsLessThan(0.01);
        await Assert.That(Math.Abs(signature.HeightMm - 200.0)).IsLessThan(0.01);
        await Assert.That(Math.Abs(signature.AreaMm2 - 7745.0)).IsLessThan(10.0);
    }

    [Test]
    public async Task Plate6010x7560x13_AxisAlong7560_Section6010x13()
    {
        // The plate from the reference model: the long side is the axis, the section is 6010×13.
        var points = TestPoints.Box(0, 0, 0, 6010, 7560, 13);
        var volume = 6010.0 * 7560.0 * 13.0;
        var signature = SectionSignature.From(3, points, volume);

        await Assert.That(signature).IsNotNull();
        await Assert.That(Math.Abs(signature!.WidthMm - 6010.0)).IsLessThan(0.01);
        await Assert.That(Math.Abs(signature.HeightMm - 13.0)).IsLessThan(0.01);
        await Assert.That(Math.Abs(signature.AreaMm2 - 6010.0 * 13.0)).IsLessThan(0.01);
    }

    [Test]
    public async Task DegeneratePoints_ReturnsNull()
    {
        await Assert.That(SectionSignature.From(4, [], 100.0)).IsNull();
        await Assert.That(SectionSignature.From(4, [new Point3(1, 1, 1)], 100.0)).IsNull();
    }

    [Test]
    public async Task ZeroVolume_ReturnsNull()
    {
        await Assert.That(SectionSignature.From(5, TestPoints.BeamAlongX(1000), 0.0)).IsNull();
    }

    [Test]
    public async Task NullPoints_Throws()
    {
        await Assert.That(() => SectionSignature.From(6, null!, 100.0)).Throws<ArgumentNullException>();
    }
}
