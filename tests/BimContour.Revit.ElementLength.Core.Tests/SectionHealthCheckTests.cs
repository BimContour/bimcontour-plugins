using BimContour.Revit.ElementLength.Core.Sections;

namespace BimContour.Revit.ElementLength.Core.Tests;

public sealed class SectionHealthCheckTests
{
    [Test]
    public async Task ConsistentValues_AreOk()
    {
        var group = PerfectPrism(area: 7600.0, length: 1000.0, assignedMass: 59.66);

        var results = SectionHealthCheck.CheckAll([group]);

        await Assert.That(results[0].Status).IsEqualTo(SectionHealthStatus.Ok);
    }

    [Test]
    public async Task AssignedMassUnitMistake_IsFlagged()
    {
        // The user entered tonnes per meter instead of kg/m: 1000× the calculated reference.
        var group = PerfectPrism(area: 7600.0, length: 1000.0, assignedMass: 59_660.0);

        var results = SectionHealthCheck.CheckAll([group]);

        await Assert.That(results[0].Status).IsEqualTo(SectionHealthStatus.SuspiciousAssignedMass);
        await Assert.That(Math.Abs(results[0].DeviationRatio - 1000.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task AssignedMassWithinTolerance_IsNotFlagged()
    {
        var group = PerfectPrism(area: 7600.0, length: 1000.0, assignedMass: 71.592); // 1.2 × calculated

        var results = SectionHealthCheck.CheckAll([group]);

        await Assert.That(results[0].Status).IsEqualTo(SectionHealthStatus.Ok);
    }

    [Test]
    public async Task MassTotalsDisagreement_IsFlagged()
    {
        // The solid volume supports a 1000 mm prism, but the member axes sum to 1500 mm: the mass
        // by running meter is 1.5× the mass by density — a section that disagrees with the geometry.
        var group = new SectionGroup(
            new SectionGroupKey(100.0, 76.0, 7600.0),
            100.0,
            76.0,
            7600.0,
            totalVolumeMm3: 7600.0 * 1000.0,
            totalLengthMm: 1500.0,
            [1L]);

        var results = SectionHealthCheck.CheckAll([group]);

        await Assert.That(results[0].Status).IsEqualTo(SectionHealthStatus.MassTotalsMismatch);
        await Assert.That(Math.Abs(results[0].DeviationRatio - 1.5)).IsLessThan(1e-9);
    }

    [Test]
    public async Task ConsensusDeviation_IsFlaggedAsAtypical()
    {
        // Six identical groups and one 10× heavier: the consensus is exact, so the heavy group
        // gets an infinite z-score and the ratio to the median.
        var groups = Enumerable.Range(0, 6).Select(_ => PerfectPrism(area: 7600.0, length: 1000.0)).ToList();
        groups.Add(PerfectPrism(area: 76_000.0, length: 1000.0));

        var results = SectionHealthCheck.CheckAll(groups);

        for (var index = 0; index < 6; index++)
            await Assert.That(results[index].Status).IsEqualTo(SectionHealthStatus.Ok);
        await Assert.That(results[6].Status).IsEqualTo(SectionHealthStatus.AtypicalCalculatedMass);
        await Assert.That(double.IsInfinity(results[6].ZScore)).IsTrue();
        await Assert.That(Math.Abs(results[6].DeviationRatio - 10.0)).IsLessThan(1e-9);
    }

    [Test]
    public async Task SpreadOutlier_IsFlaggedWithZScore()
    {
        // Masses 10, 10, 11, 12, 100: median 11, MAD 1 — only the 100 group is atypical.
        var groups = new List<SectionGroup>
        {
            PerfectPrism(area: 1273.9, length: 1000.0),
            PerfectPrism(area: 1273.9, length: 1000.0),
            PerfectPrism(area: 1401.3, length: 1000.0),
            PerfectPrism(area: 1528.7, length: 1000.0),
            PerfectPrism(area: 12_738.9, length: 1000.0)
        };

        var results = SectionHealthCheck.CheckAll(groups);

        await Assert.That(results[4].Status).IsEqualTo(SectionHealthStatus.AtypicalCalculatedMass);
        await Assert.That(results[4].ZScore).IsGreaterThan(SectionHealthCheck.AtypicalZScoreThreshold);
        for (var index = 0; index < 4; index++)
            await Assert.That(results[index].Status).IsEqualTo(SectionHealthStatus.Ok);
    }

    [Test]
    public async Task RegularSpread_IsNotFlagged()
    {
        // Masses 1…5: even the extremes stay below the z threshold against a spread of 1.
        var groups = new List<SectionGroup>();
        for (var mass = 1; mass <= 5; mass++)
            groups.Add(PerfectPrism(area: mass * 1000.0, length: 1000.0));

        var results = SectionHealthCheck.CheckAll(groups);

        foreach (var result in results)
            await Assert.That(result.Status).IsEqualTo(SectionHealthStatus.Ok);
    }

    [Test]
    public async Task FewGroups_SkipTheAtypicalCheck()
    {
        // With fewer than AtypicalMinGroupCount groups the median is noise: only the ratio checks run.
        var groups = new List<SectionGroup>
        {
            PerfectPrism(area: 7600.0, length: 1000.0),
            PerfectPrism(area: 76_000.0, length: 1000.0)
        };

        var results = SectionHealthCheck.CheckAll(groups);

        await Assert.That(results[0].Status).IsEqualTo(SectionHealthStatus.Ok);
        await Assert.That(results[1].Status).IsEqualTo(SectionHealthStatus.Ok);
    }

    /// <summary>
    ///     Builds a group whose geometry is a perfect prism: the volume equals area × length, so
    ///     the mass by running meter and the mass by density agree exactly.
    /// </summary>
    private static SectionGroup PerfectPrism(double area, double length, double? assignedMass = null)
    {
        var group = new SectionGroup(
            new SectionGroupKey(100.0, area / 100.0, area),
            100.0,
            area / 100.0,
            area,
            area * length,
            length,
            [1L])
        {
            MassPerMeterValue = assignedMass
        };

        return group;
    }
}
