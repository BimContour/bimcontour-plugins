using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;
using BimContour.Revit.SmartMarks.Core.Placement;
using BimContour.Revit.SmartMarks.Core.Results;

namespace BimContour.Revit.SmartMarks.Core.Tests;

/// <summary>The results table: status labels, formatted values and the run summary.</summary>
public sealed class TagPlacementReportTests
{
    [Test]
    public async Task Create_CountsKindsAndBuildsSummary()
    {
        var room = Room("1", "Кухня");
        var placements = new[]
        {
            new TagPlacement(room, TagPlacementKind.Inside, new PlanPoint(500, 500),
                new PlanRect(100, 300, 900, 700), 120, 0, 0),
            new TagPlacement(room, TagPlacementKind.OutsideLeader, new PlanPoint(-500, 500),
                new PlanRect(-900, 300, -100, 700), 50, 0, 0,
                new LeaderPlan(new PlanPoint(50, 500), new PlanPoint(50, 500), true,
                    LeaderOrientation.Horizontal, 550)),
            new TagPlacement(room, TagPlacementKind.InsideWithOverlap, new PlanPoint(300, 300),
                new PlanRect(0, 100, 600, 500), 0, 2, 0, note: "Осталось пересечений: 2")
        };

        var result = TagPlacementReport.Create(placements);

        await Assert.That(result.Rows.Count).IsEqualTo(3);
        await Assert.That(result.FreeCount).IsEqualTo(1);
        await Assert.That(result.OutsideCount).IsEqualTo(1);
        await Assert.That(result.OverlapCount).IsEqualTo(1);
        await Assert.That(result.HasProblems).IsTrue();
        await Assert.That(result.Rows[0].Status).IsEqualTo("Свободно");
        await Assert.That(result.Rows[1].Status).IsEqualTo("Снаружи, с выноской");
        await Assert.That(result.Rows[2].Status).IsEqualTo("Пересечения: 2");
        await Assert.That(result.Rows[1].Leader).IsEqualTo("550 мм");
    }

    [Test]
    public async Task Create_SkippedRow_HasDashLeader()
    {
        var room = Room("1", "Кухня");
        var placement = new TagPlacement(room, TagPlacementKind.Skipped, new PlanPoint(100, 100),
            new PlanRect(0, 0, 200, 200), 0, 0, 0, note: "Марка не вписывается в помещение");

        var result = TagPlacementReport.Create(new[] { placement });

        await Assert.That(result.Rows[0].Status).IsEqualTo("Нет места");
        await Assert.That(result.Rows[0].Leader).IsEqualTo("—");
        await Assert.That(result.Rows[0].Clearance).IsEqualTo("—");
        await Assert.That(result.SkippedCount).IsEqualTo(1);
    }

    private static RoomShape Room(string number, string name)
    {
        var outer = new PlanPolygon(new[]
        {
            new PlanPoint(0, 0),
            new PlanPoint(5_000, 0),
            new PlanPoint(5_000, 4_000),
            new PlanPoint(0, 4_000)
        });

        return new RoomShape("A", 1, number, name, outer, anchor: new PlanPoint(2_500, 2_000));
    }
}
