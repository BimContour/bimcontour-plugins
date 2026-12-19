namespace BimContour.UI.State;

/// <summary>The visual state of a status banner.</summary>
public enum StatusKind
{
    /// <summary>A normal message is shown.</summary>
    Normal = 0,

    /// <summary>The operation failed; the error presentation wins over a concurrent busy state.</summary>
    Error = 1,

    /// <summary>An operation is running; the busy indicator is shown.</summary>
    Busy = 2,

    /// <summary>There is nothing to show; the banner is hidden.</summary>
    Empty = 3
}
