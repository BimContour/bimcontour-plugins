using BimContour.Revit.SmartMarks.Core;
using BimContour.Revit.SmartMarks.Core.Placement;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.SmartMarks;

/// <summary>
///     User settings of «Умные марки»: the window geometry and column widths come from
///     <see cref="UiSettings" />, the placement policy is stored here. Persisted as
///     <c>settings.json</c> in the plugin's data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>Creates the settings with the documented defaults.</summary>
    public AppSettings()
    {
        WindowWidth = SmartMarksDefaults.WindowWidth;
        WindowHeight = SmartMarksDefaults.WindowHeight;
    }

    /// <summary>The placement mode.</summary>
    public TagPlacementMode Mode { get; set; } = TagPlacementMode.Auto;

    /// <summary>The preferred gap between a tag and a wall, mm.</summary>
    public double DesiredClearanceMillimeters { get; set; } = SmartMarksDefaults.DesiredClearanceMillimeters;

    /// <summary>The obstacle margin, mm.</summary>
    public double ObstacleMarginMillimeters { get; set; } = SmartMarksDefaults.ObstacleMarginMillimeters;

    /// <summary>The minimum gap between two tag heads, mm.</summary>
    public double TagMarginMillimeters { get; set; } = SmartMarksDefaults.TagMarginMillimeters;

    /// <summary>The initial outside offset, mm.</summary>
    public double OutsideOffsetMillimeters { get; set; } = SmartMarksDefaults.OutsideOffsetMillimeters;

    /// <summary>Allow outside placement with a leader.</summary>
    public bool AllowOutside { get; set; } = true;

    /// <summary>Allow relocation to a neighbour room.</summary>
    public bool AllowNeighborRoom { get; set; } = true;

    /// <summary>Move existing tags of the selected type instead of leaving them in place.</summary>
    public bool MoveExistingTags { get; set; } = true;

    /// <summary>Create tags for rooms that have none.</summary>
    public bool CreateMissingTags { get; set; } = true;

    /// <summary>The name of the last chosen room tag type, used to preselect it next time.</summary>
    public string SelectedTagTypeName { get; set; } = string.Empty;

    /// <summary>Creates the core options from the current settings.</summary>
    public TagPlacementOptions ToOptions() => new()
    {
        Mode = Mode,
        DesiredClearanceMillimeters = DesiredClearanceMillimeters,
        ObstacleMarginMillimeters = ObstacleMarginMillimeters,
        TagMarginMillimeters = TagMarginMillimeters,
        OutsideOffsetMillimeters = OutsideOffsetMillimeters,
        AllowOutside = AllowOutside,
        AllowNeighborRoom = AllowNeighborRoom
    };
}
