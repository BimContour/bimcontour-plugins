namespace BimContour.Revit.LinkedElementFinder.Core.Results;

/// <summary>
///     The outcome of resolving one element id in one linked model (or in the current document).
/// </summary>
public enum LinkedElementStatus
{
    /// <summary>The element exists and has a usable bounding box; the 3D view can be fitted to it.</summary>
    Found,

    /// <summary>
    ///     The element exists but no geometry could be measured (a room without a view, a MEP point with
    ///     no solid). It can still be reported, but the view cannot be fitted to it.
    /// </summary>
    FoundWithoutGeometry,

    /// <summary>No selected source contains an element with this id.</summary>
    NotFound,

    /// <summary>The lookup itself failed (an unreadable link, a Revit API error).</summary>
    Error
}

/// <summary>
///     Helpers for <see cref="LinkedElementStatus" />.
/// </summary>
public static class LinkedElementStatusExtensions
{
    /// <summary>Whether the element was resolved (with or without geometry).</summary>
    public static bool IsFound(this LinkedElementStatus status) =>
        status == LinkedElementStatus.Found || status == LinkedElementStatus.FoundWithoutGeometry;
}
