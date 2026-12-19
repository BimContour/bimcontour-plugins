using Autodesk.Revit.DB;

namespace BimContour.Revit.SmartMarks.Models;

/// <summary>One room tag type offered by the settings tab.</summary>
public sealed class RoomTagTypeOption
{
    /// <summary>Creates an option.</summary>
    public RoomTagTypeOption(ElementId typeId, string displayName)
    {
        TypeId = typeId;
        DisplayName = displayName;
    }

    /// <summary>The Revit type id.</summary>
    public ElementId TypeId { get; }

    /// <summary>The «family: type» label shown in the combo box.</summary>
    public string DisplayName { get; }
}
