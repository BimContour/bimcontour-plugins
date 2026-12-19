namespace BimContour.Revit.WallByFace.Core.Results;

/// <summary>
///     The state of one source element in the run: found by the filter, built, skipped (no matching
///     faces or edges) or failed.
/// </summary>
public enum BuildStatus
{
    /// <summary>The element matched the filter; nothing was built yet.</summary>
    Found,

    /// <summary>At least one element of the target category was created for the source element.</summary>
    Built,

    /// <summary>The element has no faces or edges matching the rule (or no geometry at all).</summary>
    Skipped,

    /// <summary>The element could not be processed; the message explains why.</summary>
    Error
}
