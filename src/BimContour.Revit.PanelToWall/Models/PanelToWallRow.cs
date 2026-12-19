namespace BimContour.Revit.PanelToWall.Models;

/// <summary>
///     One curtain wall captured from the model selection: the identity the table shows and the
///     outcome of the last read or run attempt. The Revit service fills the row and updates its
///     status in place; the table wraps it into a read-only view model.
/// </summary>
public sealed class PanelToWallRow
{
    /// <summary>Creates the row of one curtain wall.</summary>
    /// <param name="hostId">The curtain wall element id.</param>
    /// <param name="panelIds">The bottom-row panel ids the row shows; empty when they cannot be read.</param>
    /// <param name="panelTypeName">The bottom-row panel type name(s); empty when they cannot be read.</param>
    /// <param name="levelName">The curtain wall level name; empty when it cannot be read.</param>
    /// <param name="worksetName">The workset name; empty for a non-workshared document.</param>
    /// <param name="selectedByWall">Whether the curtain wall itself was selected instead of its panel.</param>
    /// <param name="selectedPanelIds">The selected panel ids of this curtain wall (empty when the wall was selected).</param>
    public PanelToWallRow(
        long hostId,
        IReadOnlyList<long> panelIds,
        string panelTypeName,
        string levelName,
        string worksetName,
        bool selectedByWall,
        IReadOnlyList<long> selectedPanelIds)
    {
        HostId = hostId;
        PanelIds = panelIds ?? Array.Empty<long>();
        PanelTypeName = panelTypeName ?? string.Empty;
        LevelName = levelName ?? string.Empty;
        WorksetName = worksetName ?? string.Empty;
        SelectedByWall = selectedByWall;
        SelectedPanelIds = selectedPanelIds ?? Array.Empty<long>();
    }

    /// <summary>The curtain wall element id.</summary>
    public long HostId { get; }

    /// <summary>The bottom-row panel ids shown in the table.</summary>
    public IReadOnlyList<long> PanelIds { get; }

    /// <summary>The bottom-row panel type name(s); empty when they cannot be read.</summary>
    public string PanelTypeName { get; }

    /// <summary>The curtain wall base level name; empty when it cannot be read.</summary>
    public string LevelName { get; }

    /// <summary>The workset name; empty for a non-workshared document.</summary>
    public string WorksetName { get; }

    /// <summary>Whether the curtain wall itself (not a panel) was selected.</summary>
    public bool SelectedByWall { get; }

    /// <summary>The selected panel ids of this curtain wall; empty when the wall itself was selected.</summary>
    public IReadOnlyList<long> SelectedPanelIds { get; }

    /// <summary>The outcome of the last read or run attempt.</summary>
    public PanelToWallRowStatus Status { get; set; }

    /// <summary>The reason of a skip/error, or the success note.</summary>
    public string Detail { get; set; } = string.Empty;
}
