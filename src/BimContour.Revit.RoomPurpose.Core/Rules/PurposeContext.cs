using System;
using System.Collections.Generic;

namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     The data of one processed element: its family and type names, whether it is a hatch, the host
///     wall type's parameter values and the adjacent rooms with their names and parameter values. The
///     Revit layer fills the wall values and the rooms for exactly the parameter names the rules
///     reference; a missing parameter key means «no value» for a wall rule and for a room rule alike.
/// </summary>
public sealed class PurposeContext
{
    public PurposeContext(
        IReadOnlyDictionary<string, string?> wallParameterValues,
        IReadOnlyList<PurposeRoom> rooms,
        string? familyName,
        string? typeName,
        bool isHatch)
    {
        WallParameterValues = wallParameterValues ?? throw new ArgumentNullException(nameof(wallParameterValues));
        Rooms = rooms ?? throw new ArgumentNullException(nameof(rooms));
        FamilyName = familyName;
        TypeName = typeName;
        IsHatch = isHatch;
    }

    /// <summary>The host wall type's parameter values, by parameter name; <see langword="null" /> = no value.</summary>
    public IReadOnlyDictionary<string, string?> WallParameterValues { get; }

    /// <summary>
    ///     The adjacent rooms of the door: the host document's FromRoom/ToRoom and, on a side without a
    ///     local room, the room of a loaded linked model (the Revit layer fills both); deduplicated. Empty
    ///     when the rooms are not read or the door bounds no rooms.
    /// </summary>
    public IReadOnlyList<PurposeRoom> Rooms { get; }

    /// <summary>The element's family name; <see langword="null" /> when it cannot be read.</summary>
    public string? FamilyName { get; }

    /// <summary>The element's type name; <see langword="null" /> when it cannot be read.</summary>
    public string? TypeName { get; }

    /// <summary>Whether the element is a hatch: its family or type name marks it (see <see cref="HatchDetector" />).</summary>
    public bool IsHatch { get; }

    /// <summary>A context with no names, wall or rooms: only hatch and element name rules can match.</summary>
    public static readonly PurposeContext Empty = new(
        new Dictionary<string, string?>(),
        Array.Empty<PurposeRoom>(),
        null,
        null,
        false);
}
