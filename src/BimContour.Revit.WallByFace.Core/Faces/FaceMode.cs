namespace BimContour.Revit.WallByFace.Core.Faces;

/// <summary>
///     Which faces of a source element become walls: the direction a soffit face looks along, the side
///     of the building a wall face looks at, or a side of the element's own local coordinate system.
///     The direction values keep the numbers the settings file has always stored; the side values are
///     new and an old settings file simply still loads.
/// </summary>
public enum FaceMode
{
    /// <summary>The outer side of a soffit: normals look down.</summary>
    Down = 0,

    /// <summary>The hidden side of a soffit or the top of a cover: normals look up.</summary>
    Up = 1,

    /// <summary>
    ///     The face looks away from the building (the visible outer side of a wall, a curtain panel
    ///     or a generic model): the new wall is placed outside that face.
    /// </summary>
    Exterior = 2,

    /// <summary>
    ///     The face looks into the building (the room side of a wall): the new wall is placed on that
    ///     side, so it faces the building interior.
    /// </summary>
    Interior = 3,

    /// <summary>
    ///     The side the element's local +Y axis points to (its front or facing side; for a wall the
    ///     exterior side of the wall): the wall is placed on that side of the element.
    /// </summary>
    Front = 4,

    /// <summary>The side the element's local −Y axis points to: the wall is placed behind the element.</summary>
    Back = 5,

    /// <summary>The side the element's local −X axis points to: the wall is placed on the element's left.</summary>
    Left = 6,

    /// <summary>The side the element's local +X axis points to: the wall is placed on the element's right.</summary>
    Right = 7
}
