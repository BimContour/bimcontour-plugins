using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     The AI-facing snapshot of one model element. The Revit layer fills it on the Revit thread;
///     the Core only reads it, so no Revit types appear here.
/// </summary>
public sealed class ElementDescriptor
{
    public ElementDescriptor(
        long elementId,
        string typeId,
        string category,
        string categoryDisplayName,
        string familyName,
        string typeName,
        string? currentTypeCode = null,
        IReadOnlyList<string>? materials = null,
        string? levelName = null,
        string boundingBoxDims = "",
        string? hostName = null,
        string? elementName = null,
        long typeElementId = 0,
        string? roomNames = null,
        string? elevationAboveLevel = null,
        string? neighbours = null,
        string? geometrySummary = null,
        string? structureSummary = null)
    {
        ElementId = elementId;
        TypeId = typeId ?? throw new ArgumentNullException(nameof(typeId));
        TypeElementId = typeElementId;
        Category = category ?? throw new ArgumentNullException(nameof(category));
        CategoryDisplayName = categoryDisplayName ?? throw new ArgumentNullException(nameof(categoryDisplayName));
        FamilyName = familyName ?? throw new ArgumentNullException(nameof(familyName));
        TypeName = typeName ?? throw new ArgumentNullException(nameof(typeName));
        CurrentTypeCode = currentTypeCode;
        Materials = materials ?? Array.Empty<string>();
        LevelName = levelName;
        BoundingBoxDims = boundingBoxDims ?? throw new ArgumentNullException(nameof(boundingBoxDims));
        HostName = hostName;
        ElementName = elementName;
        RoomNames = roomNames;
        ElevationAboveLevel = elevationAboveLevel;
        Neighbours = neighbours;
        GeometrySummary = geometrySummary;
        StructureSummary = structureSummary;
    }

    /// <summary>The element id inside the document.</summary>
    public long ElementId { get; }

    /// <summary>
    ///     The stable string id of the element type. The Revit layer passes the type's
    ///     <c>UniqueId</c>; the planner groups elements by this value.
    /// </summary>
    public string TypeId { get; }

    /// <summary>
    ///     The element id of the type element. The write step resolves the type by this id; the
    ///     string <see cref="TypeId" /> stays the cache and grouping key. Zero when the type could
    ///     not be resolved. Excluded from the JSON that reaches the AI prompt: the id is
    ///     document-local noise there. The cache key reads the property directly, so its
    ///     differentiation is unaffected.
    /// </summary>
    [JsonIgnore]
    public long TypeElementId { get; }

    /// <summary>The <c>BuiltInCategory</c> name, for example <c>OST_Walls</c>.</summary>
    public string Category { get; }

    /// <summary>The human-readable category name.</summary>
    public string CategoryDisplayName { get; }

    /// <summary>The family name, or an empty string for elements without a family.</summary>
    public string FamilyName { get; }

    /// <summary>The type name.</summary>
    public string TypeName { get; }

    /// <summary>The code currently set on the type, or <see langword="null" /> when the type has none.</summary>
    public string? CurrentTypeCode { get; }

    /// <summary>The material names of the element.</summary>
    public IReadOnlyList<string> Materials { get; }

    /// <summary>The level name, or <see langword="null" /> when the element is not associated with a level.</summary>
    public string? LevelName { get; }

    /// <summary>The bounding box dimensions as a preformatted string.</summary>
    public string BoundingBoxDims { get; }

    /// <summary>The host element name for hosted elements, otherwise <see langword="null" />.</summary>
    public string? HostName { get; }

    /// <summary>The element's own name as shown in the selection table, or <see langword="null" />.</summary>
    public string? ElementName { get; }

    /// <summary>
    ///     The rooms the element lives in or borders, as display names joined with <c> / </c>: a wall
    ///     carries the rooms on both sides, a door or window its from/to rooms, a piece of furniture
    ///     the room it stands in. <see langword="null" /> when no placed room contains the element.
    /// </summary>
    public string? RoomNames { get; }

    /// <summary>
    ///     The element's bottom position relative to its level, as preformatted text such as
    ///     <c>+1.20 м над отметкой уровня</c>. <see langword="null" /> when the element has no level
    ///     or no bounding box.
    /// </summary>
    public string? ElevationAboveLevel { get; }

    /// <summary>
    ///     The categories of the elements the element borders, as display names joined with a comma:
    ///     the spatial context that tells «where and next to what» the element sits. Collected for the
    ///     first instance of each type only, because the code is a type parameter: the descriptor a
    ///     type-level run sends is exactly that instance. <see langword="null" /> when nothing readable
    ///     borders the element.
    /// </summary>
    public string? Neighbours { get; }

    /// <summary>
    ///     What the element's geometry says about its role: solid volume, face count, the smallest
    ///     dimension (the thickness of a plate or lining) and the materials assigned to the solid
    ///     faces. The type's family/type name and parameters may be generic, while the geometry and
    ///     the face materials show what the element physically is in this model.
    /// </summary>
    public string? GeometrySummary { get; }

    /// <summary>
    ///     The layers of the type's compound structure — function, material and thickness, for example
    ///     «Несущий:Бетон 250 мм; Отделка1:Штукатурка 20 мм». The layer functions tell a finishing
    ///     build-up from a structural wall or slab when the type name alone does not.
    /// </summary>
    public string? StructureSummary { get; }

    /// <summary>
    ///     A cheap view of one instance of a collected type. A type-level snapshot keeps the full
    ///     descriptor of the type's representative only; the write plan and the preview expansion need
    ///     the element id and the type fields from every other instance, not its own materials or
    ///     spatial context, so those stay empty here.
    /// </summary>
    public static ElementDescriptor ForInstanceOf(ElementDescriptor typeDescriptor, long instanceId)
    {
        if (typeDescriptor is null) throw new ArgumentNullException(nameof(typeDescriptor));

        return new ElementDescriptor(
            instanceId,
            typeDescriptor.TypeId,
            typeDescriptor.Category,
            typeDescriptor.CategoryDisplayName,
            typeDescriptor.FamilyName,
            typeDescriptor.TypeName,
            typeDescriptor.CurrentTypeCode,
            typeDescriptor.Materials,
            typeDescriptor.LevelName,
            typeDescriptor.BoundingBoxDims,
            typeDescriptor.HostName,
            typeDescriptor.ElementName,
            typeDescriptor.TypeElementId,
            geometrySummary: typeDescriptor.GeometrySummary,
            structureSummary: typeDescriptor.StructureSummary);
    }
}
