using BimContour.Revit.MullionMerge.Core.Definitions;
using BimContour.Revit.MullionMerge.Core.Planning;

namespace BimContour.Revit.MullionMerge.Core.Tests;

public sealed class MergeRuleEvaluatorTests
{
    private static readonly MergeRule Rule = MergeRule.Default;

    [Test]
    public async Task MatchingSingleBay_ReturnsCandidate()
    {
        var decision = new MergeRuleEvaluator().Evaluate(Wall(), Rule, 1.0);

        await Assert.That(decision.Candidate).IsNotNull();
        await Assert.That(decision.Candidate!.GridLineId).IsEqualTo(100);
        await Assert.That(decision.Candidate.LowerPanelIds.SequenceEqual(new long[] { 11 })).IsTrue();
        await Assert.That(decision.Candidate.UpperPanelIds.SequenceEqual(new long[] { 12 })).IsTrue();
        await Assert.That(decision.Candidate.MullionIds.SequenceEqual(new long[] { 21 })).IsTrue();
        await Assert.That(decision.Candidate.Direction).IsEqualTo(MergeDirection.Up);
    }

    [Test]
    public async Task SmallCoordinateNoise_IsWithinTolerance()
    {
        var decision = new MergeRuleEvaluator().Evaluate(Wall(lineElevation: 100.4), Rule, 1.0);

        await Assert.That(decision.IsMatch).IsTrue();
    }

    [Test]
    public async Task CoordinateBeyondTolerance_IsSkipped()
    {
        var decision = new MergeRuleEvaluator().Evaluate(Wall(lineElevation: 102), Rule, 1.0);

        await Assert.That(decision.IsMatch).IsFalse();
    }

    [Test]
    public async Task NoInteriorLine_IsSkipped()
    {
        var decision = new MergeRuleEvaluator().Evaluate(Wall(lineAtBoundary: true), Rule, 1.0);

        await Assert.That(decision.Candidate).IsNull();
        await Assert.That(decision.Reason).Contains("внутренних");
    }

    [Test]
    public async Task WrongUpperPanelType_IsSkipped()
    {
        var wall = Wall(upperType: "Другая панель");

        var decision = new MergeRuleEvaluator().Evaluate(wall, Rule, 1.0);

        await Assert.That(decision.Candidate).IsNull();
        await Assert.That(decision.Reason).Contains("нужных типов");
    }

    [Test]
    public async Task MissingMullion_IsSkipped()
    {
        var decision = new MergeRuleEvaluator().Evaluate(Wall(mullions: []), Rule, 1.0);

        await Assert.That(decision.Candidate).IsNull();
        await Assert.That(decision.Reason).Contains("нет импоста");
    }

    [Test]
    public async Task OtherMullionOnTheLine_IsSkipped()
    {
        var wall = Wall(mullions:
        [
            new MullionSnapshot(21, Rule.MullionTypePatterns[0], 100, 100, 1000),
            new MullionSnapshot(22, "Другой импост", 100, 100, 1000)
        ]);

        var decision = new MergeRuleEvaluator().Evaluate(wall, Rule, 1.0);

        await Assert.That(decision.Candidate).IsNull();
        await Assert.That(decision.Reason).Contains("другого типа");
    }

    [Test]
    public async Task SinglePanelPerSideWithMultiBayLine_IsSkippedBySegmentMismatch()
    {
        var wall = Wall(existingSegments: 2);

        var decision = new MergeRuleEvaluator().Evaluate(wall, Rule, 1.0);

        await Assert.That(decision.Candidate).IsNull();
        await Assert.That(decision.Reason).Contains("сегментов");
    }

    [Test]
    public async Task MultiBayLine_WithAllColumnsMatching_ReturnsCandidateWithAllPanels()
    {
        var wall = new CurtainWallSnapshot(
            1,
            "Demo_Mullion_Curtain",
            0,
            200,
            [
                new PanelSnapshot(11, Rule.LowerPanelTypePatterns[0], 0, 100),
                new PanelSnapshot(12, Rule.LowerPanelTypePatterns[0], 0, 100),
                new PanelSnapshot(13, Rule.UpperPanelTypePatterns[1], 100, 200),
                new PanelSnapshot(14, Rule.UpperPanelTypePatterns[1], 100, 200)
            ],
            [new GridLineSnapshot(100, 100, 100, 100, 2, 0)],
            [
                new MullionSnapshot(21, Rule.MullionTypePatterns[0], 100, 100, 1000),
                new MullionSnapshot(22, Rule.MullionTypePatterns[0], 100, 100, 1000)
            ]);

        var decision = new MergeRuleEvaluator().Evaluate(wall, Rule, 1.0);

        await Assert.That(decision.IsMatch).IsTrue();
        await Assert.That(decision.Candidate!.LowerPanelIds.SequenceEqual(new long[] { 11, 12 })).IsTrue();
        await Assert.That(decision.Candidate.UpperPanelIds.SequenceEqual(new long[] { 13, 14 })).IsTrue();
    }

    [Test]
    public async Task MultiBayLine_WhenDisabledBySettings_IsSkipped()
    {
        var rule = new MergeRule(
            Rule.LowerPanelTypePatterns,
            Rule.UpperPanelTypePatterns,
            Rule.MullionTypePatterns,
            allowMultiBay: false,
            geometryToleranceMm: 1.0);
        var wall = new CurtainWallSnapshot(
            1,
            "Demo_Mullion_Curtain",
            0,
            200,
            [
                new PanelSnapshot(11, Rule.LowerPanelTypePatterns[0], 0, 100),
                new PanelSnapshot(12, Rule.UpperPanelTypePatterns[1], 100, 200),
                new PanelSnapshot(13, Rule.LowerPanelTypePatterns[0], 0, 100),
                new PanelSnapshot(14, Rule.UpperPanelTypePatterns[1], 100, 200)
            ],
            [new GridLineSnapshot(100, 100, 100, 100, 2, 0)],
            [
                new MullionSnapshot(21, Rule.MullionTypePatterns[0], 100, 100, 1000),
                new MullionSnapshot(22, Rule.MullionTypePatterns[0], 100, 100, 1000)
            ]);

        var decision = new MergeRuleEvaluator().Evaluate(wall, rule, 1.0);

        await Assert.That(decision.Candidate).IsNull();
        await Assert.That(decision.Reason).Contains("отключены");
    }

    [Test]
    public async Task WildcardPattern_MatchesBothUpperPanelFamilies()
    {
        var rule = new MergeRule(
            ["Demo_Panel_Glass_50"],
            ["Demo_Panel*Insulated*"],
            ["Demo_Mullion*Hidden*"],
            allowMultiBay: true,
            geometryToleranceMm: 1.0);
        var wall = Wall(upperType: MergeDefaults.UpperPanelTypeNameA);

        var decision = new MergeRuleEvaluator().Evaluate(wall, rule, 1.0);

        await Assert.That(decision.IsMatch).IsTrue();
    }

    [Test]
    public async Task UpperPanelTypeVariantA_IsAccepted()
    {
        var wall = Wall(upperType: MergeDefaults.UpperPanelTypeNameA);

        var decision = new MergeRuleEvaluator().Evaluate(wall, Rule, 1.0);

        await Assert.That(decision.IsMatch).IsTrue();
    }

    [Test]
    public async Task MirroredPanelPair_WithLowerHiddenMullion_ReturnsDownwardCandidate()
    {
        var wall = new CurtainWallSnapshot(
            1,
            "Demo_Mullion_Curtain",
            0,
            200,
            [
                new PanelSnapshot(11, MergeDefaults.UpperPanelTypeNameB, 0, 90),
                new PanelSnapshot(12, MergeDefaults.LowerPanelTypeName, 110, 200)
            ],
            [new GridLineSnapshot(100, 100, 100, 100, 1, 0)],
            [new MullionSnapshot(21, MergeDefaults.MullionTypeNameBottom, 100, 100, 1000)]);

        var decision = new MergeRuleEvaluator().Evaluate(wall, Rule, 1.0);

        await Assert.That(decision.Candidate).IsNotNull();
        await Assert.That(decision.Candidate!.Direction).IsEqualTo(MergeDirection.Down);
        await Assert.That(decision.Candidate.LowerPanelIds.SequenceEqual(new long[] { 11 })).IsTrue();
        await Assert.That(decision.Candidate.UpperPanelIds.SequenceEqual(new long[] { 12 })).IsTrue();
    }

    [Test]
    public async Task TwoMatchingLines_AreAmbiguous()
    {
        var same = new MergeRule("Панель", "Панель", "Импост");
        var wall = new CurtainWallSnapshot(
            1,
            "Demo_Mullion_Curtain",
            0,
            300,
            [
                new PanelSnapshot(11, "Панель", 0, 100),
                new PanelSnapshot(12, "Панель", 100, 200),
                new PanelSnapshot(13, "Панель", 200, 300)
            ],
            [
                new GridLineSnapshot(100, 100, 100, 100, 1, 0),
                new GridLineSnapshot(101, 200, 200, 200, 1, 0)
            ],
            [
                new MullionSnapshot(21, "Импост", 100, 100, 1000),
                new MullionSnapshot(22, "Импост", 200, 200, 1000)
            ]);

        var decision = new MergeRuleEvaluator().Evaluate(wall, same, 1.0);

        await Assert.That(decision.Candidate).IsNull();
        await Assert.That(decision.Reason).Contains("неоднозначна");
    }

    private static CurtainWallSnapshot Wall(
        double lineElevation = 100,
        bool lineAtBoundary = false,
        string upperType = MergeDefaults.UpperPanelTypeNameB,
        int existingSegments = 1,
        IReadOnlyList<MullionSnapshot>? mullions = null)
    {
        var elevation = lineAtBoundary ? 0 : lineElevation;
        return new CurtainWallSnapshot(
            1,
            "Demo_Mullion_Curtain",
            0,
            200,
            [
                new PanelSnapshot(11, Rule.LowerPanelTypePatterns[0], 0, 100),
                new PanelSnapshot(12, upperType, 100, 200)
            ],
            [new GridLineSnapshot(100, elevation, elevation, elevation, existingSegments, 0)],
            mullions ?? [new MullionSnapshot(21, Rule.MullionTypePatterns[0], lineElevation, lineElevation, 1000)]);
    }
}
