using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     One option of the rooms match mode combo: the mode value and its Russian label.
/// </summary>
public sealed class RoomsMatchModeOption
{
    public RoomsMatchModeOption(RoomsMatchMode mode, string label)
    {
        Mode = mode;
        Label = label;
    }

    public RoomsMatchMode Mode { get; }

    public string Label { get; }
}
