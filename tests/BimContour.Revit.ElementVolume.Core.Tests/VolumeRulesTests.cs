using BimContour.Revit.ElementVolume.Core.Materials;
using BimContour.Revit.ElementVolume.Core.Volume;

namespace BimContour.Revit.ElementVolume.Core.Tests;

public sealed class VolumeRulesTests
{
    [Test]
    public async Task SumIncluded_ExcludesFinishingMaterials()
    {
        // The live example of the reference model: concrete + tile glue + porcelain tile.
        var filter = MaterialNameFilter.Parse("Керамогранит");
        var materials = new[]
        {
            ("_01_Бетон", 3.2583),
            ("_05_Клей плиточный", 2.2430),
            ("_06_Керамогранит_Серый светлый_600х600мм", 0.9069)
        };

        var volume = VolumeRules.SumIncluded(materials, filter);

        // 3.2583 + 2.2430 = 5.5013, rounded to three decimal places.
        await Assert.That(volume).IsEqualTo(5.501);
    }

    [Test]
    public async Task SumIncluded_WithoutExclusions_CountsEveryMaterial()
    {
        var filter = MaterialNameFilter.Parse(null);
        var materials = new[] { ("Бетон", 1.111), ("Керамогранит", 2.222) };

        var volume = VolumeRules.SumIncluded(materials, filter);

        await Assert.That(volume).IsEqualTo(3.333);
    }

    [Test]
    public async Task SumIncluded_AllMaterialsExcluded_IsZero()
    {
        var filter = MaterialNameFilter.Parse("Отделка; Плитка");
        var materials = new[] { ("Отделка", 1.0), ("Плитка керамическая", 2.5) };

        var volume = VolumeRules.SumIncluded(materials, filter);

        await Assert.That(volume).IsEqualTo(0.0);
    }

    [Test]
    public async Task SumIncluded_NoMaterials_IsZero()
    {
        var volume = VolumeRules.SumIncluded([], MaterialNameFilter.Parse("Керамогранит"));

        await Assert.That(volume).IsEqualTo(0.0);
    }

    [Test]
    public async Task SumIncluded_IgnoresNonFiniteVolumes()
    {
        var filter = MaterialNameFilter.Parse(null);
        var materials = new[] { ("Бетон", 1.0), ("Странный материал", double.NaN), ("Ещё материал", double.PositiveInfinity) };

        var volume = VolumeRules.SumIncluded(materials, filter);

        await Assert.That(volume).IsEqualTo(1.0);
    }

    [Test]
    public async Task ChooseVolume_PrefersTheMaterialSumWhenRevitReportsMaterialVolumes()
    {
        // The reference stair: concrete + tile glue reported, porcelain tile excluded.
        var volume = VolumeRules.ChooseVolume(
            reportedMaterialVolumeCubicMeters: 6.4082,
            includedMaterialVolumeCubicMeters: 5.5013,
            geometricVolumeCubicMeters: 5.7);

        await Assert.That(volume).IsEqualTo(5.501);
    }

    [Test]
    public async Task ChooseVolume_FallsBackToGeometryWithoutMaterialVolumes()
    {
        // A ramp: Revit reports material areas but every material volume is zero.
        var volume = VolumeRules.ChooseVolume(
            reportedMaterialVolumeCubicMeters: 0.0,
            includedMaterialVolumeCubicMeters: 0.0,
            geometricVolumeCubicMeters: 2.4567);

        await Assert.That(volume).IsEqualTo(2.457);
    }

    [Test]
    public async Task ChooseVolume_KeepsZeroWhenEveryMaterialIsExcluded()
    {
        var volume = VolumeRules.ChooseVolume(
            reportedMaterialVolumeCubicMeters: 0.9069,
            includedMaterialVolumeCubicMeters: 0.0,
            geometricVolumeCubicMeters: 5.7);

        await Assert.That(volume).IsEqualTo(0.0);
    }

    [Test]
    public async Task ChooseVolume_NonFiniteVolumes_AreZero()
    {
        await Assert.That(VolumeRules.ChooseVolume(double.NaN, double.NaN, double.NaN)).IsEqualTo(0.0);
        await Assert.That(VolumeRules.ChooseVolume(double.PositiveInfinity, 1.0, 2.0)).IsEqualTo(2.0);
    }

    [Test]
    public async Task Round_UsesThreeDecimalsAwayFromZero()
    {
        await Assert.That(VolumeRules.Round(1.2344)).IsEqualTo(1.234);
        await Assert.That(VolumeRules.Round(1.2346)).IsEqualTo(1.235);
        await Assert.That(VolumeRules.Round(1.2345)).IsEqualTo(1.235);
        await Assert.That(VolumeRules.Round(0.0004)).IsEqualTo(0.0);
    }

    [Test]
    public async Task Round_NonFiniteVolume_IsZero()
    {
        await Assert.That(VolumeRules.Round(double.NaN)).IsEqualTo(0.0);
        await Assert.That(VolumeRules.Round(double.PositiveInfinity)).IsEqualTo(0.0);
    }

    [Test]
    public async Task NeedsWrite_EmptyValue_NeedsWrite()
    {
        await Assert.That(VolumeRules.NeedsWrite(null, 5.501)).IsTrue();
    }

    [Test]
    public async Task NeedsWrite_WithinTolerance_DoesNotNeedWrite()
    {
        await Assert.That(VolumeRules.NeedsWrite(5.501, 5.501)).IsFalse();
        await Assert.That(VolumeRules.NeedsWrite(5.5010, 5.5014)).IsFalse();
        await Assert.That(VolumeRules.NeedsWrite(5.5010, 5.5006)).IsFalse();
    }

    [Test]
    public async Task NeedsWrite_BeyondTolerance_NeedsWrite()
    {
        await Assert.That(VolumeRules.NeedsWrite(5.5010, 5.5016)).IsTrue();
        await Assert.That(VolumeRules.NeedsWrite(5.5010, 5.5004)).IsTrue();
        await Assert.That(VolumeRules.NeedsWrite(0.0, 5.501)).IsTrue();
    }

    [Test]
    public async Task NeedsWrite_CustomToleranceIsApplied()
    {
        await Assert.That(VolumeRules.NeedsWrite(5.5010, 5.5014, 0.0001)).IsTrue();
        await Assert.That(VolumeRules.NeedsWrite(5.5010, 5.5014, 0.01)).IsFalse();
    }

    [Test]
    public async Task NeedsWrite_NonFiniteComputedVolume_DoesNotNeedWrite()
    {
        await Assert.That(VolumeRules.NeedsWrite(5.501, double.NaN)).IsFalse();
        await Assert.That(VolumeRules.NeedsWrite(null, double.PositiveInfinity)).IsFalse();
    }

    [Test]
    public async Task Format_UsesInvariantCultureWithThreeDecimals()
    {
        await Assert.That(VolumeRules.Format(5.5013)).IsEqualTo("5.501");
        await Assert.That(VolumeRules.Format(0.0)).IsEqualTo("0.000");
        await Assert.That(VolumeRules.Format(1234.5)).IsEqualTo("1234.500");
    }

    [Test]
    public async Task Row_NeedsWrite_IsDerivedFromTheCalculatedStatus()
    {
        var calculated = new VolumeRow(1, "Лестницы", "Тип", 5.501, null, false, VolumeStatus.Calculated);
        var written = new VolumeRow(2, "Лестницы", "Тип", 5.501, 5.501, true, VolumeStatus.Written);
        var unchanged = new VolumeRow(3, "Лестницы", "Тип", 5.501, 5.501, true, VolumeStatus.Unchanged);

        await Assert.That(calculated.NeedsWrite).IsTrue();
        await Assert.That(written.NeedsWrite).IsFalse();
        await Assert.That(unchanged.NeedsWrite).IsFalse();
    }
}
