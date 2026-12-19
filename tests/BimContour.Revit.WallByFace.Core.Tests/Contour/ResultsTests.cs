using BimContour.Revit.WallByFace.Core.Contours;
using BimContour.Revit.WallByFace.Core.Definitions;
using BimContour.Revit.WallByFace.Core.Offsetting;
using BimContour.Revit.WallByFace.Core.Results;

namespace BimContour.Revit.WallByFace.Core.Tests;

/// <summary>The user-facing Russian texts of the plugin and the definition values persisted in the settings.</summary>
public sealed class ResultsTests
{
    [Test]
    public async Task BuildTextStatusLabel_ReturnsRussianLabels()
    {
        await Assert.That(BuildText.StatusLabel(BuildStatus.Found)).IsEqualTo("Найден");
        await Assert.That(BuildText.StatusLabel(BuildStatus.Built)).IsEqualTo("Построено");
        await Assert.That(BuildText.StatusLabel(BuildStatus.Skipped)).IsEqualTo("Пропущен");
        await Assert.That(BuildText.StatusLabel(BuildStatus.Error)).IsEqualTo("Ошибка");
    }

    [Test]
    public async Task ContourSummary_FormatsTheRunCounters()
    {
        var summary = ContourSummary.Describe(found: 4, loops: 1, built: 4, skipped: 0, errors: 0);

        await Assert.That(summary).IsEqualTo("Найдено стен: 4; контуров: 1; построено: 4; пропущено: 0; ошибок: 0");
    }

    [Test]
    public async Task ContourSummary_KeepsProblemsInTheSingleLine()
    {
        var summary = ContourSummary.Describe(found: 12, loops: 0, built: 0, skipped: 3, errors: 2);

        await Assert.That(summary).IsEqualTo("Найдено стен: 12; контуров: 0; построено: 0; пропущено: 3; ошибок: 2");
    }

    [Test]
    public async Task ContourText_Issue_DescribesEveryIssueKind()
    {
        var messages = ContourIssueKindValues()
            .Select(ContourText.Issue)
            .ToArray();

        await Assert.That(messages.Length).IsEqualTo(5);
        await Assert.That(messages.Distinct().Count()).IsEqualTo(5);
        foreach (var message in messages)
        {
            await Assert.That(string.IsNullOrWhiteSpace(message)).IsFalse();
        }
    }

    [Test]
    public async Task OffsetRequest_Centerline_UsesTheSignedDistance()
    {
        var inside = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 0.25, 0.5);
        var outside = new OffsetRequest(OffsetDirection.Outside, OffsetMode.Centerline, 0.25, 0.5);

        await Assert.That(inside.SignedDistanceFor(0.6)).IsEqualTo(0.25);
        await Assert.That(outside.SignedDistanceFor(0.6)).IsEqualTo(-0.25);
    }

    [Test]
    public async Task OffsetRequest_Flush_UsesHalfOfBothThicknesses()
    {
        var inside = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Flush, 100, 0.25);
        var outside = new OffsetRequest(OffsetDirection.Outside, OffsetMode.Flush, 100, 0.25);

        await Assert.That(inside.SignedDistanceFor(0.5)).IsEqualTo(0.375);
        await Assert.That(outside.SignedDistanceFor(0.5)).IsEqualTo(-0.375);
    }

    [Test]
    public async Task OffsetRequest_NegativeDistance_Throws()
    {
        await Assert.That(() => new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, -0.1, 0.5))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task EndpointTolerance_IsOneTenthOfAMillimeterInFeet()
    {
        await Assert.That(Math.Abs(ContourDefaults.EndpointToleranceFeet - 0.1 / 304.8)).IsLessThan(1e-15);
    }

    [Test]
    public async Task PersistedDefinitionValues_HaveStableIntegerCodes()
    {
        var projectScope = (int)SourceScope.Project;
        var activeViewScope = (int)SourceScope.ActiveView;
        var inside = (int)OffsetDirection.Inside;
        var outside = (int)OffsetDirection.Outside;
        var flush = (int)OffsetMode.Flush;
        var centerline = (int)OffsetMode.Centerline;
        var found = (int)BuildStatus.Found;
        var built = (int)BuildStatus.Built;
        var skipped = (int)BuildStatus.Skipped;
        var error = (int)BuildStatus.Error;

        await Assert.That(projectScope).IsEqualTo(0);
        await Assert.That(activeViewScope).IsEqualTo(1);
        await Assert.That(inside).IsEqualTo(0);
        await Assert.That(outside).IsEqualTo(1);
        await Assert.That(flush).IsEqualTo(0);
        await Assert.That(centerline).IsEqualTo(1);
        await Assert.That(found).IsEqualTo(0);
        await Assert.That(built).IsEqualTo(1);
        await Assert.That(skipped).IsEqualTo(2);
        await Assert.That(error).IsEqualTo(3);
    }

    [Test]
    public async Task OffsetSegment_KeepsTheSourceAndTheAppliedDistance()
    {
        var loop = ContourTestData.SquareLoop(4, 0.5);
        var request = new OffsetRequest(OffsetDirection.Inside, OffsetMode.Centerline, 0.5, 0.5);

        var offset = LoopOffsetEngine.Offset(loop, request).Loop!;

        await Assert.That(offset.Segments.Count).IsEqualTo(loop.Count);
        for (var index = 0; index < loop.Count; index++)
        {
            await Assert.That(offset.Segments[index].Source.Source.WallId).IsEqualTo(loop.Segments[index].Source.WallId);
            await Assert.That(offset.Segments[index].OffsetDistance).IsEqualTo(0.5);
        }
    }

    private static IEnumerable<ContourIssueKind> ContourIssueKindValues() =>
    [
        ContourIssueKind.OpenChain,
        ContourIssueKind.Branch,
        ContourIssueKind.Degenerate,
        ContourIssueKind.DuplicateWall,
        ContourIssueKind.TooFewWalls
    ];
}
