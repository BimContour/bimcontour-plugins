namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     Why the elements of a group were considered duplicates: their geometry coincides within the
///     tolerance, their location axes lie on one line, or a shared nested component carries the same
///     classification code as its parent and is therefore scheduled as a second record.
/// </summary>
public enum DuplicateKind
{
    /// <summary>The elements' boxes coincide within the tolerance.</summary>
    Geometry,

    /// <summary>
    ///     The elements' location axes are almost parallel, pass within the tolerance and share most of
    ///     their length. A sloped copy of a beam or a column keeps the axis but loses the box, so the
    ///     axis is compared separately from the box.
    /// </summary>
    Axis,

    /// <summary>
    ///     A shared nested component and its parent both carry the same classification code, so the
    ///     quantity schedule lists the same volume twice. The boxes may differ (the parent usually has a
    ///     frame around the leaf), so geometry alone does not catch this.
    /// </summary>
    Nested
}
