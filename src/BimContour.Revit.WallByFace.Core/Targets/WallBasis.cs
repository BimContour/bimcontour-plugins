namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     What a wall is built from when the wall mode is chosen: the faces of the source elements, or their
///     edges rebuilt as wall location curves. The edge basis builds regular walls along the element
///     contour — for instance a thin wall of the «Выступающий профиль» wall type along a railing path.
/// </summary>
public enum WallBasis
{
    /// <summary>One wall per element face, as the original wall-by-face modes do.</summary>
    Faces = 0,

    /// <summary>Regular walls along the selected element edges, one per chain, the element gives the height.</summary>
    Edges = 1
}
