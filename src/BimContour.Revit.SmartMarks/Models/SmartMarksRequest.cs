using Autodesk.Revit.DB;
using BimContour.Revit.SmartMarks.Core.Placement;

namespace BimContour.Revit.SmartMarks.Models;

/// <summary>
///     One run request from the settings tab: what to plan, which tag type to use and whether the plan
///     should be written to the model.
/// </summary>
public sealed class SmartMarksRequest
{
    /// <summary>The placement policy.</summary>
    public TagPlacementOptions Options { get; init; } = new();

    /// <summary>The selected room tag type, or null to resolve one from the view/document.</summary>
    public ElementId? TagTypeId { get; init; }

    /// <summary>Move the existing tags of the selected type instead of leaving them as obstacles.</summary>
    public bool MoveExistingTags { get; init; } = true;

    /// <summary>Create tags for rooms that have no tag of the selected type.</summary>
    public bool CreateMissingTags { get; init; } = true;

    /// <summary>Write the plan to the model; false runs a check without changing anything.</summary>
    public bool Apply { get; init; } = true;
}
