using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     Finds the rooms adjacent to a host-document element in the loaded linked models. A linked room is
///     used only on a side where the element has no room of the host document, so copying rooms from the
///     link is never needed and a model that keeps its rooms locally keeps its results.
/// </summary>
public sealed class LinkedRoomResolver
{
    /// <summary>The two sides of a door, probed in both directions from the doorway.</summary>
    private static readonly int[] Sides = { -1, 1 };

    /// <summary>The location tolerance for «the linked room is a copy of the host room» (3D).</summary>
    private static readonly double SameRoomTolerance = 0.25.FromMeters();

    private readonly ILogger _logger;
    private readonly IReadOnlyList<LinkedRoomSource> _sources;

    private int _elementsWithLinkedRooms;
    private int _linkedRooms;
    private int _probeFailures;

    public LinkedRoomResolver(ILogger logger, Document hostDocument)
    {
        _logger = logger;
        _sources = LinkedRoomSource.Collect(hostDocument, logger);
    }

    /// <summary>Whether at least one loaded link with rooms exists.</summary>
    public bool HasSources => _sources.Count > 0;

    /// <summary>The names of the linked models the rooms are read from.</summary>
    public IReadOnlyList<string> SourceNames =>
        _sources.Select(source => source.Name).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The number of elements a room was found for in the links.</summary>
    public int ElementsWithLinkedRooms => _elementsWithLinkedRooms;

    /// <summary>The number of rooms read from the links.</summary>
    public int RoomCount => _linkedRooms;

    /// <summary>The number of elements whose probe direction could not be read.</summary>
    public int ProbeFailureCount => _probeFailures;

    /// <summary>
    ///     The adjacent rooms of the element found in the links: at most one per side that has no room of
    ///     its own document. The host rooms read from FromRoom/ToRoom are passed to skip the sides they
    ///     cover — a side with a host room never gets a linked room, so the room lists of a door stay as
    ///     they were for a model with local rooms.
    /// </summary>
    public IReadOnlyList<LinkedRoom> FindRooms(FamilyInstance element, IReadOnlyList<Room> hostRooms)
    {
        var sidesToFill = 2 - hostRooms.Count;
        if (_sources.Count == 0 || sidesToFill <= 0) return Array.Empty<LinkedRoom>();

        var probe = DoorProbeGeometry.TryCreate(element);
        if (probe is null)
        {
            _probeFailures++;
            return Array.Empty<LinkedRoom>();
        }

        var found = new List<LinkedRoom>(sidesToFill);
        var seen = new HashSet<(long InstanceId, long RoomId)>();

        foreach (var side in Sides)
        {
            if (found.Count >= sidesToFill) break;
            if (IsCoveredByHostRoom(probe, side, hostRooms)) continue;

            var room = FindRoomOnSide(probe, side, hostRooms, seen);
            if (room is not null) found.Add(room);
        }

        if (found.Count == 0) return Array.Empty<LinkedRoom>();

        _elementsWithLinkedRooms++;
        _linkedRooms += found.Count;
        return found;
    }

    /// <summary>
    ///     Whether one of the host rooms already covers the side: a door whose sides are both covered by
    ///     its own rooms is not probed in the links at all.
    /// </summary>
    private static bool IsCoveredByHostRoom(DoorProbeGeometry probe, int side, IReadOnlyList<Room> hostRooms)
    {
        if (hostRooms.Count == 0) return false;

        foreach (var offset in probe.Offsets)
        {
            var point = probe.PointAt(side, offset);
            foreach (var room in hostRooms)
            {
                if (IsPointInRoom(room, point)) return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The nearest room of the links on the side: the smallest offset wins, and the first link that
    ///     has a room there. A link room that is a copy of one of the host rooms is not used and stops the
    ///     search on that side — the host room already stands for that space.
    /// </summary>
    private LinkedRoom? FindRoomOnSide(
        DoorProbeGeometry probe,
        int side,
        IReadOnlyList<Room> hostRooms,
        HashSet<(long InstanceId, long RoomId)> seen)
    {
        foreach (var offset in probe.Offsets)
        {
            var point = probe.PointAt(side, offset);

            foreach (var source in _sources)
            {
                var room = TryReadRoom(source, source.HostToLink.OfPoint(point));
                if (room is null) continue;
                if (IsSameRoomAsHostRoom(room, source, hostRooms)) return null;

                if (!seen.Add((source.InstanceId.ToLong(), room.Id.ToLong()))) return null;
                return new LinkedRoom(room, source.Name);
            }
        }

        return null;
    }

    private Room? TryReadRoom(LinkedRoomSource source, XYZ pointInLink)
    {
        try
        {
            // The linked document is read, never written: GetRoomAtPoint looks the room up in the final
            // phase of the linked project, so a demolished or another-phase room cannot be picked.
            return source.Document.GetRoomAtPoint(pointInLink);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(
                exception,
                "RoomPurpose: не удалось прочитать помещение в связанной модели {LinkName}.",
                source.Name);
            return null;
        }
    }

    private static bool IsPointInRoom(Room room, XYZ point)
    {
        try
        {
            return room.IsPointInRoom(point);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    ///     Whether the linked room is a copy of one of the host rooms: the same 3D location within the
    ///     tolerance. A room of another level sits higher or lower, and two different rooms of one level
    ///     have their reference points far apart, so a copied room is the only match.
    /// </summary>
    private static bool IsSameRoomAsHostRoom(Room linkedRoom, LinkedRoomSource source, IReadOnlyList<Room> hostRooms)
    {
        if (hostRooms.Count == 0) return false;

        var linkedLocation = TryReadLocation(linkedRoom);
        if (linkedLocation is null) return false;
        var linkedPoint = source.LinkToHost.OfPoint(linkedLocation);

        foreach (var hostRoom in hostRooms)
        {
            var hostLocation = TryReadLocation(hostRoom);
            if (hostLocation is null) continue;
            if (hostLocation.DistanceTo(linkedPoint) <= SameRoomTolerance) return true;
        }

        return false;
    }

    private static XYZ? TryReadLocation(Room room)
    {
        try
        {
            return (room.Location as LocationPoint)?.Point;
        }
        catch
        {
            return null;
        }
    }
}
