using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;
using BimContour.Revit.SmartMarks.Core.Placement;

namespace BimContour.Revit.SmartMarks.Core.Tests;

/// <summary>The leader geometry: the end stays inside the room, the line is axis-aligned when possible.</summary>
public sealed class LeaderPlannerTests
{
    [Test]
    public async Task Plan_OutsideRight_ProducesHorizontalLeaderInsideRoom()
    {
        var room = Room(0, 0, 5_000, 4_000);
        var plan = LeaderPlanner.Plan(room, new PlanPoint(7_000, 2_000), Options());

        await Assert.That(plan).IsNotNull();
        await Assert.That(plan!.Orientation).IsEqualTo(LeaderOrientation.Horizontal);
        await Assert.That(room.Contains(plan.End)).IsTrue();
        await Assert.That(plan.End.X).IsLessThan(5_000);
        await Assert.That(plan.End.Y).IsEqualTo(2_000);
    }

    [Test]
    public async Task Plan_OutsideTop_ProducesVerticalLeaderInsideRoom()
    {
        var room = Room(0, 0, 5_000, 4_000);
        var plan = LeaderPlanner.Plan(room, new PlanPoint(2_500, 7_000), Options());

        await Assert.That(plan).IsNotNull();
        await Assert.That(plan!.Orientation).IsEqualTo(LeaderOrientation.Vertical);
        await Assert.That(room.Contains(plan.End)).IsTrue();
        await Assert.That(plan.End.Y).IsLessThan(4_000);
        await Assert.That(plan.End.X).IsEqualTo(2_500);
    }

    [Test]
    public async Task Plan_HeadAtAnchor_ReturnsNull()
    {
        var room = Room(0, 0, 5_000, 4_000);
        var plan = LeaderPlanner.Plan(room, new PlanPoint(2_500, 2_000), Options());

        await Assert.That(plan).IsNull();
    }

    [Test]
    public async Task Plan_HeadOffsetFromTheLine_ProducesAnElbow()
    {
        var room = Room(0, 0, 5_000, 4_000);
        // The head is above the room: the horizontal line is clamped to the room, so the leader needs
        // a vertical segment along the tag edge and then a horizontal run to the wall.
        var plan = LeaderPlanner.Plan(room, new PlanPoint(7_000, 9_000), Options());

        await Assert.That(plan).IsNotNull();
        await Assert.That(plan!.HasElbow).IsTrue();
        await Assert.That(room.Contains(plan.End)).IsTrue();
        await Assert.That(plan.Elbow.Y).IsEqualTo(plan.End.Y);
    }

    private static RoomShape Room(double minX, double minY, double maxX, double maxY)
    {
        var outer = new PlanPolygon(new[]
        {
            new PlanPoint(minX, minY),
            new PlanPoint(maxX, minY),
            new PlanPoint(maxX, maxY),
            new PlanPoint(minX, maxY)
        });

        return new RoomShape("A", 1, "1", "Комната", outer,
            anchor: new PlanPoint((minX + maxX) / 2.0, (minY + maxY) / 2.0));
    }

    private static TagPlacementOptions Options() => new()
    {
        LeaderInsetMillimeters = 50,
        DesiredClearanceMillimeters = 100
    };
}
