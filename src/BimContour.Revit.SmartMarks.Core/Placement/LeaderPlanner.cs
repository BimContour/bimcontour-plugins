using System;
using BimContour.Revit.SmartMarks.Core.Geometry;
using BimContour.Revit.SmartMarks.Core.Model;

namespace BimContour.Revit.SmartMarks.Core.Placement;

/// <summary>
///     Builds the leader of a tag placed outside its room (or in a neighbour room): the end is pulled a
///     fixed inset inside the room from the first wall hit, and the leader is axis-aligned where the
///     room allows it. The algorithm is deliberately deterministic: the same room, head and options
///     produce the same plan, which keeps repeated runs stable.
/// </summary>
public static class LeaderPlanner
{
    private const double MinimumDirectionLength = 1e-6;
    private const int PullInsideSteps = 24;

    /// <summary>
    ///     Computes a leader from <paramref name="head" /> back into <paramref name="room" />. Returns
    ///     null when no end can be placed inside the room (a degenerate room or a head exactly on the
    ///     room anchor).
    /// </summary>
    public static LeaderPlan? Plan(RoomShape room, PlanPoint head, TagPlacementOptions options)
    {
        if (room is null) throw new ArgumentNullException(nameof(room));

        options = options.Normalize();
        var anchor = room.Anchor;
        var inset = options.LeaderInsetMillimeters;

        var horizontal = Math.Abs(head.X - anchor.X) >= Math.Abs(head.Y - anchor.Y);
        return horizontal
            ? PlanHorizontal(room, head, anchor, inset) ?? PlanDiagonal(room, head, anchor, inset)
            : PlanVertical(room, head, anchor, inset) ?? PlanDiagonal(room, head, anchor, inset);
    }

    private static LeaderPlan? PlanHorizontal(
        RoomShape room, PlanPoint head, PlanPoint anchor, double inset)
    {
        if (Math.Abs(head.X - anchor.X) < MinimumDirectionLength) return null;

        var lineY = Clamp(head.Y, room.Bounds.MinY + inset, room.Bounds.MaxY - inset);
        if (room.Bounds.Height <= inset * 2.0) lineY = room.Bounds.Center.Y;

        var origin = new PlanPoint(anchor.X, lineY);
        var direction = new PlanPoint(head.X >= origin.X ? 1.0 : -1.0, 0.0);
        if (!room.TryRayHit(origin, direction, out var hit, out _)) return null;

        var end = PullInside(room, hit.Offset(-direction.X * inset, 0.0), anchor);
        if (end is null) return null;

        var endPoint = end.Value;
        var elbow = new PlanPoint(endPoint.X, head.Y);
        var length = head.DistanceTo(elbow) + elbow.DistanceTo(endPoint);
        return new LeaderPlan(endPoint, elbow, true, LeaderOrientation.Horizontal, length);
    }

    private static LeaderPlan? PlanVertical(
        RoomShape room, PlanPoint head, PlanPoint anchor, double inset)
    {
        if (Math.Abs(head.Y - anchor.Y) < MinimumDirectionLength) return null;

        var lineX = Clamp(head.X, room.Bounds.MinX + inset, room.Bounds.MaxX - inset);
        if (room.Bounds.Width <= inset * 2.0) lineX = room.Bounds.Center.X;

        var origin = new PlanPoint(lineX, anchor.Y);
        var direction = new PlanPoint(0.0, head.Y >= origin.Y ? 1.0 : -1.0);
        if (!room.TryRayHit(origin, direction, out var hit, out _)) return null;

        var end = PullInside(room, hit.Offset(0.0, -direction.Y * inset), anchor);
        if (end is null) return null;

        var endPoint = end.Value;
        var elbow = new PlanPoint(head.X, endPoint.Y);
        var length = head.DistanceTo(elbow) + elbow.DistanceTo(endPoint);
        return new LeaderPlan(endPoint, elbow, true, LeaderOrientation.Vertical, length);
    }

    private static LeaderPlan? PlanDiagonal(
        RoomShape room, PlanPoint head, PlanPoint anchor, double inset)
    {
        var dx = head.X - anchor.X;
        var dy = head.Y - anchor.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length < MinimumDirectionLength) return null;

        var direction = new PlanPoint(dx / length, dy / length);
        if (!room.TryRayHit(anchor, direction, out var hit, out _)) return null;

        var end = PullInside(room, hit.Offset(-direction.X * inset, -direction.Y * inset), anchor);
        if (end is null) return null;

        var endPoint = end.Value;
        var visibleLength = head.DistanceTo(endPoint);
        return new LeaderPlan(endPoint, endPoint, false, LeaderOrientation.None, visibleLength);
    }

    /// <summary>
    ///     Returns <paramref name="candidate" /> when it is inside the room; otherwise walks it toward the
    ///     anchor until the first inside point. The anchor of a placed room is inside by construction, so
    ///     the walk always succeeds for a valid room.
    /// </summary>
    private static PlanPoint? PullInside(RoomShape room, PlanPoint candidate, PlanPoint anchor)
    {
        if (room.Contains(candidate)) return candidate;

        for (var step = 1; step <= PullInsideSteps; step++)
        {
            var t = step / (double)PullInsideSteps;
            var point = new PlanPoint(
                candidate.X + (anchor.X - candidate.X) * t,
                candidate.Y + (anchor.Y - candidate.Y) * t);
            if (room.Contains(point)) return point;
        }

        return room.Contains(anchor) ? anchor : null;
    }

    private static double Clamp(double value, double minimum, double maximum) =>
        value < minimum ? minimum : (value > maximum ? maximum : value);
}
