namespace BimContour.Revit.PanelToWall.Models;

/// <summary>
///     The result of reading the model selection: one row per curtain wall, the number of selected
///     elements and the number of selected elements that were ignored (not a curtain wall or panel),
///     plus the document key the rows belong to.
/// </summary>
public sealed class PanelToWallSelection
{
    /// <summary>Creates the selection.</summary>
    /// <param name="rows">The curtain wall rows, ordered by host id.</param>
    /// <param name="selectedElementCount">How many elements the model selection contained.</param>
    /// <param name="ignoredElementCount">How many selected elements were not curtain walls or panels.</param>
    /// <param name="documentKey">The key of the document the rows were read from.</param>
    public PanelToWallSelection(
        IReadOnlyList<PanelToWallRow> rows,
        int selectedElementCount,
        int ignoredElementCount,
        string documentKey)
    {
        Rows = rows;
        SelectedElementCount = selectedElementCount;
        IgnoredElementCount = ignoredElementCount;
        DocumentKey = documentKey;
    }

    /// <summary>The curtain wall rows.</summary>
    public IReadOnlyList<PanelToWallRow> Rows { get; }

    /// <summary>How many elements the model selection contained.</summary>
    public int SelectedElementCount { get; }

    /// <summary>How many selected elements were not curtain walls or panels.</summary>
    public int IgnoredElementCount { get; }

    /// <summary>The key of the document the rows were read from.</summary>
    public string DocumentKey { get; }
}
