namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     How many adjacent rooms must satisfy a room rule.
/// </summary>
public enum RoomsMatchMode
{
    /// <summary>At least one adjacent room satisfies the condition; the default for «Помещения».</summary>
    Any,

    /// <summary>
    ///     Every adjacent room satisfies the condition and the door has both rooms; the default for
    ///     «Помещения (имя)».
    /// </summary>
    All
}
