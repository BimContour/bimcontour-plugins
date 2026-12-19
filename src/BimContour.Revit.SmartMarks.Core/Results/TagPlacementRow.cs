using BimContour.Revit.SmartMarks.Core.Placement;

namespace BimContour.Revit.SmartMarks.Core.Results;

/// <summary>
///     One row of the «Результаты» table: the room, the chosen position, the free-space metrics and the
///     leader. All strings are built in the domain so the table only binds already formatted values.
/// </summary>
public sealed class TagPlacementRow
{
    /// <summary>Creates a row.</summary>
    public TagPlacementRow(
        int number,
        string roomNumber,
        string roomName,
        string status,
        string position,
        string clearance,
        string leader,
        string note,
        long roomId,
        TagPlacementKind kind)
    {
        Number = number;
        RoomNumber = roomNumber ?? string.Empty;
        RoomName = roomName ?? string.Empty;
        Status = status ?? string.Empty;
        Position = position ?? string.Empty;
        Clearance = clearance ?? string.Empty;
        Leader = leader ?? string.Empty;
        Note = note ?? string.Empty;
        RoomId = roomId;
        Kind = kind;
    }

    /// <summary>The sequential row number, starting at one.</summary>
    public int Number { get; }

    /// <summary>The room number.</summary>
    public string RoomNumber { get; }

    /// <summary>The room name.</summary>
    public string RoomName { get; }

    /// <summary>The placement status.</summary>
    public string Status { get; }

    /// <summary>The tag anchor as «X; Y», mm.</summary>
    public string Position { get; }

    /// <summary>The gap to the room boundary, mm.</summary>
    public string Clearance { get; }

    /// <summary>The visible leader length, mm.</summary>
    public string Leader { get; }

    /// <summary>A short note (neighbour room, residual overlap); the Revit layer may refine it.</summary>
    public string Note { get; set; }

    /// <summary>The Revit room id.</summary>
    public long RoomId { get; }

    /// <summary>The placement kind.</summary>
    public TagPlacementKind Kind { get; }

    /// <summary>The created or moved Revit tag id; zero until the Revit layer applies the plan.</summary>
    public long TagId { get; set; }
}
