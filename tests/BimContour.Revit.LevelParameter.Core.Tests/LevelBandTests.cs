using BimContour.Revit.LevelParameter.Core.Planning;

namespace BimContour.Revit.LevelParameter.Core.Tests;

public sealed class LevelBandTests
{
    private static readonly LevelElevation[] Parking = [new("parking", -16.9), new("l1", -5.9), new("l2", 8.1), new("l3", 18.8)];

    [Test]
    public async Task ElevationInsideBand_ReturnsThatLevel()
    {
        await Assert.That(LevelBand.KeyFor(-10.0, Parking, 0.3)).IsEqualTo("parking");
        await Assert.That(LevelBand.KeyFor(0.0, Parking, 0.3)).IsEqualTo("l1");
        await Assert.That(LevelBand.KeyFor(10.0, Parking, 0.3)).IsEqualTo("l2");
        await Assert.That(LevelBand.KeyFor(20.0, Parking, 0.3)).IsEqualTo("l3");
    }

    [Test]
    public async Task ElevationExactlyOnLevelDatum_BelongsToThatLevel()
    {
        await Assert.That(LevelBand.KeyFor(-5.9, Parking, 0.3)).IsEqualTo("l1");
        await Assert.That(LevelBand.KeyFor(8.1, Parking, 0.3)).IsEqualTo("l2");
    }

    [Test]
    public async Task ElevationWithinToleranceBelowDatum_StaysOnTheLevel()
    {
        // A fixture sitting a few centimeters below the slab must not drop into the band below.
        await Assert.That(LevelBand.KeyFor(8.0, Parking, 0.3)).IsEqualTo("l2");
    }

    [Test]
    public async Task ElevationBelowToleranceBelowDatum_DropsIntoTheBandBelow()
    {
        await Assert.That(LevelBand.KeyFor(7.0, Parking, 0.3)).IsEqualTo("l1");
    }

    [Test]
    public async Task ElevationBelowFirstBand_ClampsToLowestLevel()
    {
        await Assert.That(LevelBand.KeyFor(-50.0, Parking, 0.3)).IsEqualTo("parking");
    }

    [Test]
    public async Task ElevationAboveLastBand_ClampsToHighestLevel()
    {
        await Assert.That(LevelBand.KeyFor(200.0, Parking, 0.3)).IsEqualTo("l3");
    }

    [Test]
    public async Task NoLevels_ReturnsNull()
    {
        await Assert.That(LevelBand.KeyFor(0.0, [], 0.3)).IsNull();
    }

    [Test]
    public async Task ElevationExactlyAtBandCeiling_BelongsToLevelAbove()
    {
        // Band of l1 ends at l2.Elevation - tolerance; exactly there the level above starts.
        await Assert.That(LevelBand.KeyFor(7.8, Parking, 0.3)).IsEqualTo("l2");
    }

    [Test]
    public async Task SingleLevel_EverythingBelongsToIt()
    {
        var single = new[] { new LevelElevation("only", 10.0) };

        await Assert.That(LevelBand.KeyFor(-100.0, single, 0.3)).IsEqualTo("only");
        await Assert.That(LevelBand.KeyFor(10.0, single, 0.3)).IsEqualTo("only");
        await Assert.That(LevelBand.KeyFor(1000.0, single, 0.3)).IsEqualTo("only");
    }

    [Test]
    public async Task NullLevels_Throws()
    {
        await Assert.That(() => LevelBand.KeyFor(0.0, null!, 0.3)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ZeroTolerance_BandStartsExactlyOnTheDatum()
    {
        await Assert.That(LevelBand.KeyFor(8.1, Parking, 0.0)).IsEqualTo("l2");
        await Assert.That(LevelBand.KeyFor(8.099, Parking, 0.0)).IsEqualTo("l1");
    }

    [Test]
    public async Task SpanCrossingTwoBands_LargerPartAbove_GoesToUpperLevel()
    {
        // l1 band ends at 7.8: 0.8 of the span lies in l1 and 2.2 in l2.
        await Assert.That(LevelBand.KeyForSpan(7.0, 10.0, Parking, 0.3)).IsEqualTo("l2");
    }

    [Test]
    public async Task SpanCrossingTwoBands_LargerPartBelow_GoesToLowerLevel()
    {
        // 0.8 of the span lies in l1 and only 0.2 in l2.
        await Assert.That(LevelBand.KeyForSpan(7.0, 8.0, Parking, 0.3)).IsEqualTo("l1");
    }

    [Test]
    public async Task SpanCrossingThreeBands_MiddleBandLargest_GoesToMiddleLevel()
    {
        // parking takes 0.8, l1 takes all 14.0 between -6.2 and 7.8, l2 takes 0.2.
        await Assert.That(LevelBand.KeyForSpan(-7.0, 8.0, Parking, 0.3)).IsEqualTo("l1");
    }

    [Test]
    public async Task SpanWithEqualOverlaps_TieGoesToLowerLevel()
    {
        // Dyadic values keep both overlaps exactly 2.0; the boundary is 10.0 and the span 8.0..12.0.
        var twoBands = new[] { new LevelElevation("low", 0.0), new LevelElevation("high", 10.0) };

        await Assert.That(LevelBand.KeyForSpan(8.0, 12.0, twoBands, 0.0)).IsEqualTo("low");
    }

    [Test]
    public async Task ZeroHeightSpanOnBandBoundary_FallsBackToBottomPoint()
    {
        // No positive overlap anywhere; the boundary point belongs to the level above (KeyFor).
        await Assert.That(LevelBand.KeyForSpan(7.8, 7.8, Parking, 0.3)).IsEqualTo("l2");
    }

    [Test]
    public async Task SpanEntirelyBelowFirstBand_ClampsToLowestLevel()
    {
        await Assert.That(LevelBand.KeyForSpan(-50.0, -40.0, Parking, 0.3)).IsEqualTo("parking");
    }

    [Test]
    public async Task SpanAboveLastBand_ClampsToHighestLevel()
    {
        await Assert.That(LevelBand.KeyForSpan(100.0, 105.0, Parking, 0.3)).IsEqualTo("l3");
    }

    [Test]
    public async Task SpanWithNoLevels_ReturnsNull()
    {
        await Assert.That(LevelBand.KeyForSpan(0.0, 1.0, [], 0.3)).IsNull();
    }
}
