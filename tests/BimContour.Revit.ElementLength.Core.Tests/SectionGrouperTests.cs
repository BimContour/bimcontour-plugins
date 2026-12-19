using BimContour.Revit.ElementLength.Core.Sections;

namespace BimContour.Revit.ElementLength.Core.Tests;

public sealed class SectionGrouperTests
{
    private static SectionSignature Signature(long elementId, double width, double height, double area, double volumeMm3 = 0.0, double lengthMm = 0.0) =>
        new(elementId, width, height, area, volumeMm3, lengthMm);

    [Test]
    public async Task SameKeySignatures_FormOneGroup()
    {
        var groups = SectionGrouper.Group(
        [
            Signature(11, 200, 200, 7600.0),
            Signature(12, 200, 200, 7620.0)
        ]);

        await Assert.That(groups).Count().IsEqualTo(1);
        await Assert.That(groups[0].Count).IsEqualTo(2);
        await Assert.That(groups[0].ElementIds).IsEquivalentTo([11L, 12L]);
    }

    [Test]
    public async Task Group_AveragesTheSectionSizes()
    {
        var groups = SectionGrouper.Group(
        [
            Signature(11, 200, 200, 7600.0),
            Signature(12, 200.3, 199.7, 7560.0)
        ]);

        await Assert.That(groups).Count().IsEqualTo(1);
        await Assert.That(Math.Abs(groups[0].WidthMm - 200.15)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(groups[0].HeightMm - 199.85)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(groups[0].AreaMm2 - 7580.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task DifferentKeySignatures_FormSeparateGroups()
    {
        var groups = SectionGrouper.Group(
        [
            Signature(11, 200, 200, 7600.0),
            Signature(12, 300, 200, 7744.0)
        ]);

        await Assert.That(groups).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Groups_AreOrderedBySize()
    {
        var groups = SectionGrouper.Group(
        [
            Signature(13, 300, 200, 7744.0),
            Signature(11, 200, 200, 7600.0),
            Signature(12, 200, 200, 7620.0)
        ]);

        await Assert.That(groups).Count().IsEqualTo(2);
        await Assert.That(groups[0].WidthMm).IsEqualTo(200);
        await Assert.That(groups[1].WidthMm).IsEqualTo(300);
    }

    [Test]
    public async Task CalculatedMass_IsAreaTimes7850()
    {
        var groups = SectionGrouper.Group([Signature(11, 200, 200, 7600.0)]);

        await Assert.That(Math.Abs(groups[0].CalculatedMassPerMeterKg - 7600.0 * 7850.0 / 1_000_000.0))
            .IsLessThan(1e-9);
    }

    [Test]
    public async Task TotalMass_IsSumOfMemberVolumesTimesDensity()
    {
        var groups = SectionGrouper.Group(
        [
            Signature(11, 200, 200, 7600.0, 7_600_000.0),
            Signature(12, 200, 200, 7620.0, 7_620_000.0)
        ]);

        await Assert.That(groups).Count().IsEqualTo(1);
        // The volume is a sum over the members, not an average.
        await Assert.That(Math.Abs(groups[0].TotalVolumeMm3 - 15_220_000.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(groups[0].TotalMassKg - 15_220_000.0 * 7850.0 / 1_000_000_000.0))
            .IsLessThan(1e-9);
    }

    [Test]
    public async Task DensityOverride_ChangesTheCalculatedAndTotalMass()
    {
        var group = SectionGrouper.Group([Signature(11, 200, 200, 7600.0, 7_600_000.0)])[0];

        await Assert.That(group.DensityKgPerCubicMeter).IsEqualTo(7850.0);

        group.DensityKgPerCubicMeter = 2700.0;

        await Assert.That(Math.Abs(group.CalculatedMassPerMeterKg - 7600.0 * 2700.0 / 1_000_000.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(group.TotalMassKg - 7_600_000.0 * 2700.0 / 1_000_000_000.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task MassByLength_IsMassPerMeterTimesTheSumOfLengths()
    {
        var group = SectionGrouper.Group(
        [
            Signature(11, 200, 200, 7600.0, 7_600_000.0, 1000.0),
            Signature(12, 200, 200, 7620.0, 11_430_000.0, 1500.0)
        ])[0];

        await Assert.That(Math.Abs(group.TotalLengthMm - 2500.0)).IsLessThan(1e-9);

        // No assigned mass — the fallback is the calculated per-meter mass (area × density).
        await Assert.That(Math.Abs(group.MassByLengthKg - group.AreaMm2 * 7850.0 / 1_000_000.0 * 2500.0 / 1000.0))
            .IsLessThan(1e-9);

        group.MassPerMeterValue = 59.7;
        await Assert.That(Math.Abs(group.MassByLengthKg - 59.7 * 2500.0 / 1000.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task Merge_CombinesCountsIdsAndWeightedAverages()
    {
        var first = SectionGrouper.Group(
        [
            Signature(11, 200, 200, 7600.0),
            Signature(12, 200.3, 199.7, 7560.0)
        ])[0];
        var second = SectionGrouper.Group([Signature(13, 300, 200, 7744.0)])[0];

        first.DensityKgPerCubicMeter = 8000.0;
        second.DensityKgPerCubicMeter = 7900.0;
        var merged = first.MergeWith(second);

        await Assert.That(merged.Count).IsEqualTo(3);
        await Assert.That(merged.ElementIds).IsEquivalentTo([11L, 12L, 13L]);
        await Assert.That(Math.Abs(merged.WidthMm - (200.15 * 2 + 300.0) / 3.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(merged.AreaMm2 - (7580.0 * 2 + 7744.0) / 3.0)).IsLessThan(1e-9);
        await Assert.That(Math.Abs(merged.DensityKgPerCubicMeter - (8000.0 * 2 + 7900.0) / 3.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task Merge_KeepsTheMassOnlyWhenBothGroupsCarryTheSameValue()
    {
        var first = SectionGrouper.Group([Signature(11, 200, 200, 7600.0)])[0];
        var second = SectionGrouper.Group([Signature(12, 200, 200, 7600.0)])[0];

        first.MassPerMeterValue = 59.7;
        var sameValue = first.MergeWith(new SectionGroup(second.Key, 200, 200, 7600.0, 0.0, 0.0, [12L]) { MassPerMeterValue = 59.7 });

        var secondWithOtherValue = new SectionGroup(second.Key, 200, 200, 7600.0, 0.0, 0.0, [12L]) { MassPerMeterValue = 60.1 };
        var differentValue = first.MergeWith(secondWithOtherValue);

        await Assert.That(sameValue.MassPerMeterValue).IsEqualTo(59.7);
        await Assert.That(differentValue.MassPerMeterValue).IsNull();
    }

    [Test]
    public async Task MergeOfList_CombinesAllGroups()
    {
        var groups = SectionGrouper.Group(
        [
            Signature(11, 200, 200, 7600.0),
            Signature(12, 200, 200, 7620.0),
            Signature(13, 300, 200, 7744.0)
        ]);

        var merged = SectionGrouper.Merge(groups);

        await Assert.That(merged.Count).IsEqualTo(3);
    }

    [Test]
    public async Task MergeOfEmptyList_Throws()
    {
        await Assert.That(() => SectionGrouper.Merge([])).Throws<ArgumentException>();
    }
}
