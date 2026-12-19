using System;

namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     One element of one model version as the comparison sees it: the identity that survives
///     versions (<see cref="UniqueId" />), the document-local id, the display fields and the
///     classification code.
/// </summary>
public sealed class ElementSnapshot
{
    /// <summary>Creates the snapshot of one element.</summary>
    /// <param name="elementId">The document-local element id as a <see cref="long" />.</param>
    /// <param name="uniqueId">The Revit unique id; the comparison key that survives file versions.</param>
    /// <param name="categoryName">The element category name; empty when the category is unreadable.</param>
    /// <param name="familyName">The family name; empty for an element without a type.</param>
    /// <param name="typeName">The type (symbol) name; empty for an element without a type.</param>
    /// <param name="name">The element name.</param>
    /// <param name="levelName">The level name; empty when the element has no readable level.</param>
    /// <param name="classificationCode">The classification code; trimmed, empty when not filled.</param>
    /// <param name="isRoom">Whether the element is a room.</param>
    /// <param name="sourceKey">
    ///     The identity of the source document the element belongs to; empty for the compared model
    ///     itself, the link identity for an element of a loaded linked model.
    /// </param>
    /// <param name="sourceName">The source display name; empty for the compared model itself.</param>
    /// <param name="geometry">
    ///     The geometry fingerprint of the element; <see langword="null" /> when the geometry was not
    ///     read, <see cref="ElementGeometry.None" /> when the element has no geometric representation.
    /// </param>
    public ElementSnapshot(
        long elementId,
        string uniqueId,
        string categoryName,
        string familyName,
        string typeName,
        string name,
        string levelName,
        string? classificationCode = null,
        bool isRoom = false,
        string? sourceKey = null,
        string? sourceName = null,
        ElementGeometry? geometry = null)
    {
        ElementId = elementId;
        UniqueId = uniqueId ?? throw new ArgumentNullException(nameof(uniqueId));
        CategoryName = categoryName ?? string.Empty;
        FamilyName = familyName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        Name = name ?? string.Empty;
        LevelName = levelName ?? string.Empty;
        ClassificationCode = classificationCode?.Trim() ?? string.Empty;
        IsRoom = isRoom;
        SourceKey = sourceKey?.Trim() ?? string.Empty;
        SourceName = sourceName?.Trim() ?? string.Empty;
        Geometry = geometry;
    }

    /// <summary>The document-local Revit element id as a <see cref="long" />.</summary>
    public long ElementId { get; }

    /// <summary>The Revit unique id; identifies the same element across file versions.</summary>
    public string UniqueId { get; }

    /// <summary>The element category name; empty when the category is unreadable.</summary>
    public string CategoryName { get; }

    /// <summary>The family name; empty for an element without a type.</summary>
    public string FamilyName { get; }

    /// <summary>The type (symbol) name; empty for an element without a type.</summary>
    public string TypeName { get; }

    /// <summary>The element name.</summary>
    public string Name { get; }

    /// <summary>The level name; empty when the element has no readable level.</summary>
    public string LevelName { get; }

    /// <summary>The classification code, trimmed; empty when the parameter is not filled.</summary>
    public string ClassificationCode { get; }

    /// <summary>
    ///     Whether the element is a room. Rooms form the code-less block of the classifier table and carry the
    ///     area totals of the parameters tab, so the snapshot keeps the flag instead of re-reading the
    ///     category name.
    /// </summary>
    public bool IsRoom { get; }

    /// <summary>
    ///     The identity of the source document the element belongs to: empty for the compared model
    ///     itself, the link identity for an element of a loaded linked model. The match key includes
    ///     it, so an element of a model never pairs with an element of a link.
    /// </summary>
    public string SourceKey { get; }

    /// <summary>The display name of the source: empty for the compared model, the link name otherwise.</summary>
    public string SourceName { get; }

    /// <summary>Whether the element comes from a loaded linked model rather than the compared model.</summary>
    public bool IsFromLink => SourceKey.Length > 0;

    /// <summary>
    ///     The geometry fingerprint of the element: <see langword="null" /> when the geometry was not
    ///     read, <see cref="ElementGeometry.None" /> when the element has no geometric representation.
    /// </summary>
    public ElementGeometry? Geometry { get; }

    /// <inheritdoc />
    public override string ToString() => $"#{ElementId} {UniqueId} {CategoryName} {FamilyName}: {TypeName}";
}
