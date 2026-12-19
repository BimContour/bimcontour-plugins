using Autodesk.Revit.DB;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     The local coordinate system of a source element in the element-side modes: the horizontal front
///     (+Y) and right (+X) axes the user picks the front, back, left or right side with. Up is the world
///     +Z: those modes build vertical walls, so an element lying on its side has no usable local frame.
/// </summary>
/// <remarks>
///     The front axis is the element's own facing direction: the local +Y of the placement transform of
///     a family instance or a curtain panel, and the exterior side of a wall
///     (<see cref="Wall.Orientation" />). The right axis is the front turned 90° clockwise seen from
///     above, so (right, front, up) is a right-handed frame and right = front × up. An element whose
///     front axis is more than 60° away from horizontal (a horizontal slab, a lying panel) cannot give
///     the four vertical sides and is reported as skipped.
/// </remarks>
internal sealed class ElementLocalFrame
{
    private const double MinimumHorizontalLength = 0.5;

    private ElementLocalFrame(XYZ front, XYZ right)
    {
        Front = front;
        Right = right;
    }

    /// <summary>The front (+Y) axis of the element, horizontal and unit length.</summary>
    public XYZ Front { get; }

    /// <summary>The right (+X) axis of the element, horizontal and unit length: front × up.</summary>
    public XYZ Right { get; }

    /// <summary>
    ///     Reads the local frame of the element; <see langword="null" /> when the element kind has no
    ///     local axes or its front axis is not horizontal.
    /// </summary>
    public static ElementLocalFrame? TryCreate(Element element)
    {
        var front = TryReadFront(element);
        if (front is null) return null;

        var horizontal = new XYZ(front.X, front.Y, 0);
        var length = horizontal.GetLength();
        if (length < MinimumHorizontalLength) return null;

        front = horizontal.Multiply(1.0 / length);
        var right = new XYZ(front.Y, -front.X, 0);
        return new ElementLocalFrame(front, right);
    }

    private static XYZ? TryReadFront(Element element) => element switch
    {
        Panel panel => panel.Transform.BasisY,
        FamilyInstance instance => instance.GetTransform().BasisY,
        Wall wall => wall.Orientation,
        _ => null
    };
}
