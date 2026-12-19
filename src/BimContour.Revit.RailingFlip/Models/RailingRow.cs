namespace BimContour.Revit.RailingFlip.Models;

/// <summary>
///     One railing captured from the model selection: the identity the table shows and the outcome
///     of the last turn attempt. The Revit service fills the row; the turn updates its status in
///     place; the table wraps it into a read-only view model.
/// </summary>
public sealed class RailingRow
{
    /// <summary>Creates the row of one railing.</summary>
    /// <param name="elementId">The Revit element id.</param>
    /// <param name="typeName">The railing type name; empty when it cannot be read.</param>
    /// <param name="levelName">The railing base level name; empty when it cannot be read.</param>
    /// <param name="worksetName">The workset name; empty for a non-workshared document.</param>
    public RailingRow(long elementId, string typeName, string levelName, string worksetName)
    {
        ElementId = elementId;
        TypeName = typeName ?? string.Empty;
        LevelName = levelName ?? string.Empty;
        WorksetName = worksetName ?? string.Empty;
    }

    /// <summary>The Revit element id.</summary>
    public long ElementId { get; }

    /// <summary>The railing type name.</summary>
    public string TypeName { get; }

    /// <summary>The railing base level name.</summary>
    public string LevelName { get; }

    /// <summary>The workset name; empty for a non-workshared document.</summary>
    public string WorksetName { get; }

    /// <summary>The outcome of the last turn attempt; <see cref="RailingRowStatus.Pending" /> before it.</summary>
    public RailingRowStatus Status { get; set; }

    /// <summary>The API detail of the failure, or an empty string.</summary>
    public string Detail { get; set; } = string.Empty;
}
