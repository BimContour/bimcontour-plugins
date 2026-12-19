using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.SmartMarks.Core.Model;

namespace BimContour.Revit.SmartMarks.Models;

/// <summary>
///     A room read from the view: the Revit room, its core shape and the level elevation used for the
///     tag head Z.
/// </summary>
public sealed class RoomSnapshot
{
    /// <summary>Creates a snapshot.</summary>
    public RoomSnapshot(Room room, RoomShape shape, double elevation)
    {
        Room = room;
        Shape = shape;
        Elevation = elevation;
    }

    /// <summary>The Revit room.</summary>
    public Room Room { get; }

    /// <summary>The core room shape.</summary>
    public RoomShape Shape { get; }

    /// <summary>The room level elevation, feet.</summary>
    public double Elevation { get; }
}
