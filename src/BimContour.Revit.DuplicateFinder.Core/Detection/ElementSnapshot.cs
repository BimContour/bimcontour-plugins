using BimContour.Revit.DuplicateFinder.Core.Geometry;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     An element as the duplicate detector sees it: stable identity, the category it belongs to, the
///     display fields and the axis-aligned box of its geometry in the document's coordinates. Built by
///     the Revit layer, compared here so the matching rules are unit-tested without Revit.
/// </summary>
public sealed class ElementSnapshot
{
    /// <summary>Creates a snapshot of one element.</summary>
    /// <param name="elementId">The Revit element id as a <see cref="long" />.</param>
    /// <param name="uniqueId">The Revit unique id.</param>
    /// <param name="categoryId">The id of the element's category as a <see cref="long" />.</param>
    /// <param name="categoryName">The category name shown in the results table.</param>
    /// <param name="levelName">The level the element belongs to.</param>
    /// <param name="familyName">The family name of the element.</param>
    /// <param name="typeName">The type name of the element.</param>
    /// <param name="mark">The «Марка» parameter value (instance, then type), may be empty.</param>
    /// <param name="hostId">The id of the element's host; <c>&lt;= 0</c> when the host is unknown.</param>
    /// <param name="hostName">The host element name, may be empty.</param>
    /// <param name="bounds">The element's box in feet, in the document's coordinates.</param>
    /// <param name="superComponentId">
    ///     The id of the parent element this element is a shared nested component of; <c>&lt;= 0</c>
    ///     when the element is not nested.
    /// </param>
    /// <param name="classificationCode">
    ///     The classification code read from the configured parameter (type first, then instance); empty
    ///     when the parameter is not filled. A shared nested component with the same code as its parent
    ///     is scheduled twice, so the code is the second duplicate criterion.
    /// </param>
    /// <param name="axis">
    ///     The location axis of a linear element; empty for an element without a straight location curve.
    ///     Two elements on one axis are duplicates even when their boxes differ, so the axis is the third
    ///     duplicate criterion.
    /// </param>
    public ElementSnapshot(
        long elementId,
        string uniqueId,
        long categoryId,
        string categoryName,
        string levelName,
        string familyName,
        string typeName,
        string mark,
        long hostId,
        string hostName,
        Bounds3 bounds,
        long superComponentId = 0,
        string? classificationCode = null,
        Axis3 axis = default)
    {
        ElementId = elementId;
        UniqueId = uniqueId;
        CategoryId = categoryId;
        CategoryName = categoryName;
        LevelName = levelName;
        FamilyName = familyName;
        TypeName = typeName;
        Mark = mark;
        HostId = hostId;
        HostName = hostName;
        Bounds = bounds;
        SuperComponentId = superComponentId;
        ClassificationCode = classificationCode?.Trim() ?? string.Empty;
        Axis = axis;
    }

    /// <summary>The Revit element id as a <see cref="long" />.</summary>
    public long ElementId { get; }

    /// <summary>The Revit unique id; survives id changes and identifies the element across sessions.</summary>
    public string UniqueId { get; }

    /// <summary>
    ///     The id of the element's category as a <see cref="long" />; negative for Revit's built-in
    ///     categories. The geometric rule only compares elements of one category.
    /// </summary>
    public long CategoryId { get; }

    /// <summary>The category name shown in the results table; empty when the category is not readable.</summary>
    public string CategoryName { get; }

    /// <summary>The name of the element's level; empty when the level is not readable.</summary>
    public string LevelName { get; }

    /// <summary>The element's family name; empty for an element without a family.</summary>
    public string FamilyName { get; }

    /// <summary>The element's type name; empty for an element without a type.</summary>
    public string TypeName { get; }

    /// <summary>The «Марка» parameter value (instance, then type); empty when it is not filled.</summary>
    public string Mark { get; }

    /// <summary>The id of the element's host; <c>&lt;= 0</c> when the element does not report a host.</summary>
    public long HostId { get; }

    /// <summary>The host element name; empty when the host is unknown.</summary>
    public string HostName { get; }

    /// <summary>The element's geometry box in feet, in the document's coordinates.</summary>
    public Bounds3 Bounds { get; }

    /// <summary>
    ///     The id of the parent element this element is a shared nested component of; <c>&lt;= 0</c> when
    ///     the element is not nested.
    /// </summary>
    public long SuperComponentId { get; }

    /// <summary>
    ///     The classification code read from the configured parameter (type first, then instance); empty
    ///     when the parameter is not filled. Kept trimmed: the code is compared case-insensitively.
    /// </summary>
    public string ClassificationCode { get; }

    /// <summary>
    ///     The location axis of a linear element; empty when the element has no straight location curve.
    ///     An element on the same axis as another one is its duplicate even when the boxes differ.
    /// </summary>
    public Axis3 Axis { get; }

    /// <summary>
    ///     Whether the element has a measurable box; an element without one is excluded from matching.
    /// </summary>
    public bool HasGeometry => !Bounds.IsEmpty;

    /// <summary>Whether the element has a straight location axis to compare.</summary>
    public bool HasAxis => !Axis.IsEmpty;

    /// <inheritdoc />
    public override string ToString() => $"#{ElementId} {CategoryName} {FamilyName}: {TypeName} {Bounds}";
}
