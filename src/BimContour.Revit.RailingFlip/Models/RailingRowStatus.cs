namespace BimContour.Revit.RailingFlip.Models;

/// <summary>
///     The outcome of the last turn attempt for one selected railing. The UI resolves each value to
///     its localized status text; the enum itself carries no user-facing strings.
/// </summary>
public enum RailingRowStatus
{
    /// <summary>The railing is in the table and the turn has not been run for it in this operation.</summary>
    Pending,

    /// <summary>The railing trajectory was turned in the committed transaction.</summary>
    Done,

    /// <summary>Revit refused to turn this railing's trajectory; the detail holds the reason.</summary>
    Error,

    /// <summary>The railing's workset is not owned by the current user and could not be checked out.</summary>
    WorksetNotEditable,

    /// <summary>The element id no longer resolves to a railing in the document.</summary>
    NotFound
}
