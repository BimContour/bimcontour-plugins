using Autodesk.Revit.DB;

namespace BimContour.Revit.RoomPurpose.Services;

/// <summary>
///     One element the fill processes: a door instance or a hatch window instance, with the hatch flag
///     and the family/type names read from the element.
/// </summary>
public sealed record PurposeElement(
    FamilyInstance Instance,
    bool IsHatch,
    string? FamilyName,
    string? TypeName);
