namespace BimContour.Revit.PanelToWall.Models;

/// <summary>The outcome of the last read or run for one curtain wall row.</summary>
public enum PanelToWallRowStatus
{
    /// <summary>The row matches the replaceable pattern and will be processed.</summary>
    Ready,

    /// <summary>The row does not match the pattern; <see cref="PanelToWallRow.Detail" /> says why.</summary>
    Skipped,

    /// <summary>The row was processed successfully.</summary>
    Done,

    /// <summary>The row failed; <see cref="PanelToWallRow.Detail" /> holds the API message.</summary>
    Error,

    /// <summary>The workset of the curtain wall could not be checked out.</summary>
    WorksetNotEditable,

    /// <summary>The curtain wall was deleted or cannot be resolved by id.</summary>
    NotFound
}
