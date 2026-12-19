using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     A source element snapshot taken outside any transaction: the element itself, the solid bodies
///     its geometry contributes (instance geometry unwrapped) and the world bounds of every solid.
///     The bounds match the solids of the temporary mass basis one to one, which is how the faces of
///     the mass are mapped back to their source elements.
/// </summary>
internal sealed class SourceElementInfo
{
    /// <summary>Creates the snapshot.</summary>
    public SourceElementInfo(Element element, long elementId, string categoryName, string name,
        string familyName, string typeName, string levelName, IReadOnlyList<Solid> solids,
        IReadOnlyList<BoundingBoxXYZ> solidBounds)
    {
        Element = element;
        ElementId = elementId;
        CategoryName = categoryName;
        Name = name;
        FamilyName = familyName;
        TypeName = typeName;
        LevelName = levelName;
        Solids = solids;
        SolidBounds = solidBounds;
    }

    /// <summary>The live source element; only valid on the Revit thread within the run.</summary>
    public Element Element { get; }

    /// <summary>The source element id.</summary>
    public long ElementId { get; }

    /// <summary>The source category name.</summary>
    public string CategoryName { get; }

    /// <summary>The element name.</summary>
    public string Name { get; }

    /// <summary>The family name of a family instance; empty otherwise.</summary>
    public string FamilyName { get; }

    /// <summary>The type name; empty when the element has no type.</summary>
    public string TypeName { get; }

    /// <summary>The level name; empty when unknown.</summary>
    public string LevelName { get; }

    /// <summary>
    ///     The solid bodies of the element, already in world coordinates. Used by the mass basis builder
    ///     before the first transaction; the side modes re-read the geometry per element, because a
    ///     <see cref="Solid" /> is invalidated by the document regeneration of the previous commit.
    /// </summary>
    public IReadOnlyList<Solid> Solids { get; }

    /// <summary>The world bounding box of every solid, in the same order.</summary>
    public IReadOnlyList<BoundingBoxXYZ> SolidBounds { get; }
}
