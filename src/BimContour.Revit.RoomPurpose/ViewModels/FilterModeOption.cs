using BimContour.Revit.RoomPurpose.Core.Rules;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     One option of the door filter mode combo: the mode value and its Russian label.
/// </summary>
public sealed class FilterModeOption
{
    public FilterModeOption(DoorFilterMode mode, string label)
    {
        Mode = mode;
        Label = label;
    }

    public DoorFilterMode Mode { get; }

    public string Label { get; }
}
