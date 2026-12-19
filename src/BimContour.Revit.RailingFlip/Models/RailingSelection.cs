namespace BimContour.Revit.RailingFlip.Models;

/// <summary>
///     The result of reading the current model selection: the railings found in it and how many
///     selected elements were not railings. The document key identifies the document the rows belong
///     to, so the turn can refuse a stale list after the user switches documents.
/// </summary>
public sealed class RailingSelection
{
    /// <summary>Creates the selection result.</summary>
    /// <param name="rows">The selected railings, ordered by element id.</param>
    /// <param name="selectedElementCount">The total number of selected elements.</param>
    /// <param name="documentKey">The identity of the active document.</param>
    public RailingSelection(IReadOnlyList<RailingRow> rows, int selectedElementCount, string documentKey)
    {
        Rows = rows;
        SelectedElementCount = selectedElementCount;
        DocumentKey = documentKey;
    }

    /// <summary>The selected railings, ordered by element id.</summary>
    public IReadOnlyList<RailingRow> Rows { get; }

    /// <summary>The total number of selected elements in the active document.</summary>
    public int SelectedElementCount { get; }

    /// <summary>How many selected elements were skipped because they are not railings.</summary>
    public int IgnoredElementCount => Math.Max(0, SelectedElementCount - Rows.Count);

    /// <summary>The identity of the document the rows belong to.</summary>
    public string DocumentKey { get; }
}
