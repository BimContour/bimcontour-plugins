using BimContour.Revit.LevelParameter.Core.Planning;

namespace BimContour.Revit.LevelParameter.Core.Tests;

public sealed class LevelFallbackTests
{
    private static readonly LevelElevation[] Building =
    [
        new("b2", -8.4),
        new("b1", -3.3),
        new("landing-b1", -1.2),
        new("l1", 0.0),
        new("landing1", 1.8),
        new("l2", 5.1)
    ];

    [Test]
    public async Task ConfiguredBand_ReturnsItself()
    {
        var configured = new HashSet<string> { "l1", "l2" };

        await Assert.That(LevelFallback.Resolve("l2", Building, configured)).IsEqualTo("l2");
    }

    [Test]
    public async Task UnconfiguredBand_ReturnsNearestConfiguredBelow()
    {
        var configured = new HashSet<string> { "l1", "l2" };

        await Assert.That(LevelFallback.Resolve("landing1", Building, configured)).IsEqualTo("l1");
    }

    [Test]
    public async Task SeveralUnconfiguredBandsBelow_SkipsToTheNearestConfigured()
    {
        var configured = new HashSet<string> { "b1", "l2" };

        await Assert.That(LevelFallback.Resolve("landing1", Building, configured)).IsEqualTo("b1");
    }

    [Test]
    public async Task UnconfiguredBandWithNothingConfiguredBelow_ReturnsNull()
    {
        var configured = new HashSet<string> { "l1", "l2" };

        await Assert.That(LevelFallback.Resolve("b2", Building, configured)).IsNull();
        await Assert.That(LevelFallback.Resolve("landing-b1", Building, configured)).IsNull();
    }

    [Test]
    public async Task HighestLevelUnconfigured_FallsBackToTheLevelBelow()
    {
        var configured = new HashSet<string> { "l1" };

        await Assert.That(LevelFallback.Resolve("l2", Building, configured)).IsEqualTo("l1");
    }

    [Test]
    public async Task EmptyConfiguredSet_ReturnsNull()
    {
        await Assert.That(LevelFallback.Resolve("l1", Building, new HashSet<string>())).IsNull();
    }

    [Test]
    public async Task UnknownBandKey_ReturnsNull()
    {
        var configured = new HashSet<string> { "l1" };

        await Assert.That(LevelFallback.Resolve("missing", Building, configured)).IsNull();
    }

    [Test]
    public async Task EmptyBandKey_ReturnsNull()
    {
        var configured = new HashSet<string> { "l1" };

        await Assert.That(LevelFallback.Resolve(string.Empty, Building, configured)).IsNull();
    }

    [Test]
    public async Task NullLevels_Throws()
    {
        await Assert.That(() => LevelFallback.Resolve("l1", null!, new HashSet<string>())).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task NullConfiguredKeys_Throws()
    {
        await Assert.That(() => LevelFallback.Resolve("l1", Building, null!)).Throws<ArgumentNullException>();
    }
}
