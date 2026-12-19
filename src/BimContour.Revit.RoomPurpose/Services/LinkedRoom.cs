using Autodesk.Revit.DB.Architecture;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     A room found in a loaded linked model: the room itself and the linked model's name for the run
///     diagnostics. The room is read only for its name and parameter values — nothing is copied into the
///     host document.
/// </summary>
public sealed record LinkedRoom(Room Room, string SourceName);
