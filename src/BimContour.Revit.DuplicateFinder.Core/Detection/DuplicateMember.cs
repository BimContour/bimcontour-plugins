namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     One element of a duplicate cluster: the element itself, its role in the group and its deviation
///     from the group's primary element, already converted to the units the window shows.
/// </summary>
public sealed class DuplicateMember
{
    /// <summary>Creates a cluster member.</summary>
    /// <param name="element">The element snapshot.</param>
    /// <param name="isPrimary">Whether the element is the group's primary (kept) element.</param>
    /// <param name="centerDeviationMm">The centre offset from the primary element, in millimetres.</param>
    /// <param name="sizeDeviationMm">The size difference from the primary element, in millimetres.</param>
    /// <param name="overlapPercent">The shared volume relative to the smaller box, in percent.</param>
    public DuplicateMember(
        ElementSnapshot element,
        bool isPrimary,
        double centerDeviationMm,
        double sizeDeviationMm,
        double overlapPercent)
    {
        Element = element;
        IsPrimary = isPrimary;
        CenterDeviationMm = centerDeviationMm;
        SizeDeviationMm = sizeDeviationMm;
        OverlapPercent = overlapPercent;
    }

    /// <summary>The element snapshot.</summary>
    public ElementSnapshot Element { get; }

    /// <summary>
    ///     Whether the element is the group's primary element — the one with the smallest readable element
    ///     id (on Revit 2022/2023 ids read as negative sort last).
    /// </summary>
    public bool IsPrimary { get; }

    /// <summary>The centre offset from the primary element, in millimetres.</summary>
    public double CenterDeviationMm { get; }

    /// <summary>The size difference from the primary element, in millimetres.</summary>
    public double SizeDeviationMm { get; }

    /// <summary>The shared volume relative to the smaller box, in percent.</summary>
    public double OverlapPercent { get; }
}
