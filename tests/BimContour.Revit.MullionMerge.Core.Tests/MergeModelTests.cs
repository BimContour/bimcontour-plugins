using BimContour.Revit.MullionMerge.Core.Definitions;
using BimContour.Revit.MullionMerge.Core.Geometry;
using BimContour.Revit.MullionMerge.Core.Results;

namespace BimContour.Revit.MullionMerge.Core.Tests;

public sealed class MergeModelTests
{
    [Test]
    public async Task DefaultRule_UsesTheSourceModelTypeNames()
    {
        var rule = MergeRule.Default;

        await Assert.That(rule.LowerPanelTypePatterns.Single()).IsEqualTo("Demo_Panel_Glass_50");
        await Assert.That(rule.UpperPanelTypePatterns.Contains("Demo_Panel_Insulated_235")).IsTrue();
        await Assert.That(rule.UpperPanelTypePatterns.Contains("Demo_Panel_Insulated_180_235")).IsTrue();
        await Assert.That(rule.MullionTypePatterns.Contains("Demo_Mullion_Hidden_Top")).IsTrue();
        await Assert.That(rule.MullionTypePatterns.Contains("Demo_Mullion_Hidden")).IsTrue();
        await Assert.That(rule.AllowMultiBay).IsTrue();
        await Assert.That(rule.GeometryToleranceMm).IsEqualTo(1.0);
    }

    [Test]
    public async Task Rule_TrimsNames()
    {
        var rule = new MergeRule("  Низ  ", " Верх ", " Импост ");

        await Assert.That(rule.LowerPanelTypePatterns.Single()).IsEqualTo("Низ");
        await Assert.That(rule.UpperPanelTypePatterns.Single()).IsEqualTo("Верх");
        await Assert.That(rule.MullionTypePatterns.Single()).IsEqualTo("Импост");
    }

    [Test]
    public async Task BoxSnapshot_ComparesWithTolerance()
    {
        var before = new BoxSnapshot(0, 0, 0, 10, 20, 30);
        var after = new BoxSnapshot(0.5, 0, 0, 10, 20, 30.9);

        await Assert.That(before.IsNear(after, 1.0)).IsTrue();
        await Assert.That(before.IsNear(after, 0.1)).IsFalse();
    }

    [Test]
    public async Task RunSummary_CountsStatuses()
    {
        var result = new MergeRunResult("Demo_Mullion_Curtain",
        [
            new MergeReportRow(1, "Demo_Mullion_Curtain", MergeStatus.Applied, "ok", [11]),
            new MergeReportRow(2, "Demo_Mullion_Curtain", MergeStatus.Skipped, "skip", []),
            new MergeReportRow(3, "Demo_Mullion_Curtain", MergeStatus.Error, "err", [])
        ]);

        await Assert.That(result.AppliedCount).IsEqualTo(1);
        await Assert.That(result.SkippedCount).IsEqualTo(1);
        await Assert.That(result.ErrorCount).IsEqualTo(1);
        await Assert.That(MergeText.RunSummary(result))
            .IsEqualTo("Тип «Demo_Mullion_Curtain»: изменено 1, пропущено 1, ошибок 1.");
    }

    [Test]
    public async Task ParsePatterns_SplitsLinesAndSemicolons_Deduplicates()
    {
        var patterns = MergeRule.ParsePatterns(" Тип A ; Тип B\r\nтип a\n\nТип C ");

        await Assert.That(patterns.SequenceEqual(new[] { "Тип A", "Тип B", "Тип C" })).IsTrue();
    }

    [Test]
    public async Task TypePatternMatcher_IsCaseInsensitive_AndSupportsWildcards()
    {
        await Assert.That(TypePatternMatcher.Matches("Demo_Panel_Insulated_180_235", "demo_panel*insulated*")).IsTrue();
        await Assert.That(TypePatternMatcher.Matches("Demo_Mullion_235x50", "Demo_Mullion_235?50")).IsTrue();
        await Assert.That(TypePatternMatcher.Matches("Demo_Mullion_250x50", "Demo_Mullion_235*")).IsFalse();
    }

    [Test]
    public async Task Rule_RejectsNonPositiveTolerance()
    {
        var thrown = false;
        try
        {
            _ = new MergeRule(["Низ"], ["Верх"], ["Импост"], true, 0);
        }
        catch (ArgumentOutOfRangeException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }
}
