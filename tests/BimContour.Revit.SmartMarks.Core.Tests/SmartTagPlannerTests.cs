using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;
using BimContour.Revit.SmartMarks.Core.Placement;

namespace BimContour.Revit.SmartMarks.Core.Tests;

/// <summary>The placement policy: free spots, obstacle avoidance, outside and neighbour fallbacks.</summary>
public sealed class SmartTagPlannerTests
{
    private static readonly TagFootprint Footprint = new(800, 400);

    [Test]
    public async Task Plan_EmptyRoom_PlacesTagInside()
    {
        var room = Room("A", 0, 0, 5_000, 4_000);
        var result = Planner().Plan(new[] { room }, Array.Empty<TagObstacle>(), Array.Empty<PlanRect>(),
            Footprint, Options());

        var placement = result.Placements[0];
        await Assert.That(placement.Kind).IsEqualTo(TagPlacementKind.Inside);
        await Assert.That(room.Contains(placement.Rect)).IsTrue();
        await Assert.That(placement.ObstacleCount).IsEqualTo(0);
    }

    [Test]
    public async Task Plan_ObstacleInTheMiddle_DoesNotOverlapIt()
    {
        var room = Room("A", 0, 0, 5_000, 4_000);
        var obstacleRect = new PlanRect(2_200, 1_800, 2_800, 2_200);
        var obstacle = new TagObstacle(10, "Мебель", obstacleRect);

        var result = Planner().Plan(new[] { room }, new[] { obstacle }, Array.Empty<PlanRect>(),
            Footprint, Options());

        var placement = result.Placements[0];
        await Assert.That(placement.Kind).IsEqualTo(TagPlacementKind.Inside);
        await Assert.That(placement.Rect.IntersectsWith(obstacleRect.Inflate(50))).IsFalse();
        await Assert.That(placement.ObstacleCount).IsEqualTo(0);
    }

    [Test]
    public async Task Plan_RoomCoveredByObstacle_GoesOutsideWithLeader()
    {
        var room = Room("A", 0, 0, 3_000, 2_000);
        var obstacle = new TagObstacle(10, "Стена", new PlanRect(0, 0, 3_000, 2_000));
        var options = Options(allowOutside: true, allowNeighbor: false);
        options.Mode = TagPlacementMode.Auto;

        var result = Planner().Plan(new[] { room }, new[] { obstacle }, Array.Empty<PlanRect>(),
            Footprint, options, new PlanRect(-10_000, -10_000, 10_000, 10_000));

        var placement = result.Placements[0];
        await Assert.That(placement.Kind).IsEqualTo(TagPlacementKind.OutsideLeader);
        await Assert.That(room.Contains(placement.Head)).IsFalse();
        await Assert.That(placement.Leader).IsNotNull();
        await Assert.That(room.Contains(placement.Leader!.End)).IsTrue();
    }

    [Test]
    public async Task Plan_TwoAdjacentRooms_KeepsTagMargin()
    {
        var first = Room("A", 0, 0, 2_000, 2_000);
        var second = Room("B", 2_000, 0, 4_000, 2_000);

        var result = Planner().Plan(new[] { first, second }, Array.Empty<TagObstacle>(),
            Array.Empty<PlanRect>(), Footprint, Options());

        var a = result.Placements[0].Rect;
        var b = result.Placements[1].Rect;
        await Assert.That(a.IntersectsWith(b)).IsFalse();
        await Assert.That(a.DistanceTo(b)).IsGreaterThanOrEqualTo(99.0);
    }

    [Test]
    public async Task Plan_TinyRoom_RelocatesToNeighbourWithLeader()
    {
        var source = Room("A", 0, 0, 600, 500, groupKey: "Кв-1");
        var neighbour = Room("B", 1_500, 0, 5_000, 3_000, groupKey: "Кв-1");
        var obstacle = new TagObstacle(10, "Стена", new PlanRect(0, 0, 600, 500));
        var options = Options(allowOutside: false, allowNeighbor: true);
        options.MaxNeighborRooms = 4;

        var result = Planner().Plan(new[] { source, neighbour }, new[] { obstacle },
            Array.Empty<PlanRect>(), Footprint, options);

        var placement = result.Placements[0];
        await Assert.That(placement.Kind).IsEqualTo(TagPlacementKind.NeighborLeader);
        await Assert.That(placement.NeighborRoomKey).IsEqualTo("B");
        await Assert.That(source.Contains(placement.Head)).IsFalse();
        await Assert.That(placement.Leader).IsNotNull();
        await Assert.That(source.Contains(placement.Leader!.End)).IsTrue();
    }

    [Test]
    public async Task Plan_InsideOnly_DoesNotLeaveTheRoom()
    {
        var room = Room("A", 0, 0, 3_000, 2_000);
        var obstacle = new TagObstacle(10, "Стена", new PlanRect(0, 0, 3_000, 2_000));
        var options = Options(allowOutside: true, allowNeighbor: true);
        options.Mode = TagPlacementMode.InsideOnly;

        var result = Planner().Plan(new[] { room }, new[] { obstacle }, Array.Empty<PlanRect>(),
            Footprint, options, new PlanRect(-10_000, -10_000, 10_000, 10_000));

        await Assert.That(result.Placements[0].Kind).IsEqualTo(TagPlacementKind.InsideWithOverlap);
        await Assert.That(room.Contains(result.Placements[0].Head)).IsTrue();
    }

    [Test]
    public async Task Plan_OutsideOnly_PutsTagOutside()
    {
        var room = Room("A", 0, 0, 5_000, 4_000);
        var options = Options(allowOutside: true, allowNeighbor: false);
        options.Mode = TagPlacementMode.OutsideOnly;

        var result = Planner().Plan(new[] { room }, Array.Empty<TagObstacle>(), Array.Empty<PlanRect>(),
            Footprint, options, new PlanRect(-10_000, -10_000, 10_000, 10_000));

        var placement = result.Placements[0];
        await Assert.That(placement.Kind).IsEqualTo(TagPlacementKind.OutsideLeader);
        await Assert.That(room.Contains(placement.Head)).IsFalse();
        await Assert.That(room.Contains(placement.Leader!.End)).IsTrue();
    }

    [Test]
    public async Task Plan_PrefersDesiredClearanceFromWalls()
    {
        var room = Room("A", 0, 0, 5_000, 4_000);
        var options = Options();
        options.DesiredClearanceMillimeters = 200;
        options.GridStepMillimeters = 50;

        var result = Planner().Plan(new[] { room }, Array.Empty<TagObstacle>(), Array.Empty<PlanRect>(),
            Footprint, options);

        await Assert.That(result.Placements[0].ClearanceMillimeters).IsGreaterThanOrEqualTo(200.0);
    }

    [Test]
    public async Task Plan_IsDeterministic()
    {
        var room = Room("A", 0, 0, 5_000, 4_000);
        var obstacle = new TagObstacle(10, "Мебель", new PlanRect(2_000, 1_000, 2_500, 1_500));
        var options = Options();

        var first = Planner().Plan(new[] { room }, new[] { obstacle }, Array.Empty<PlanRect>(), Footprint, options);
        var second = Planner().Plan(new[] { room }, new[] { obstacle }, Array.Empty<PlanRect>(), Footprint, options);

        await Assert.That(first.Placements[0].Head.X).IsEqualTo(second.Placements[0].Head.X);
        await Assert.That(first.Placements[0].Head.Y).IsEqualTo(second.Placements[0].Head.Y);
        await Assert.That(first.Placements[0].Kind).IsEqualTo(second.Placements[0].Kind);
    }

    private static SmartTagPlanner Planner() => new();

    private static TagPlacementOptions Options(bool allowOutside = false, bool allowNeighbor = false) => new()
    {
        DesiredClearanceMillimeters = 100,
        ObstacleMarginMillimeters = 50,
        TagMarginMillimeters = 100,
        GridStepMillimeters = 50,
        GridSubdivisions = 24,
        MaxCandidatesPerRoom = 4_000,
        AllowOutside = allowOutside,
        AllowNeighborRoom = allowNeighbor,
        AllowBestEffort = true,
        AvoidExistingTags = false
    };

    private static RoomShape Room(string key, double minX, double minY, double maxX, double maxY,
        string? groupKey = null)
    {
        var outer = new PlanPolygon(new[]
        {
            new PlanPoint(minX, minY),
            new PlanPoint(maxX, minY),
            new PlanPoint(maxX, maxY),
            new PlanPoint(minX, maxY)
        });

        return new RoomShape(key, key.GetHashCode(StringComparison.Ordinal), key, "Комната", outer,
            anchor: new PlanPoint((minX + maxX) / 2.0, (minY + maxY) / 2.0), groupKey: groupKey);
    }
}
