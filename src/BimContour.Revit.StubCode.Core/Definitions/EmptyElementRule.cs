namespace BimContour.Revit.StubCode.Core.Definitions;

/// <summary>
///     The rule of a stub element: an element that cannot be shown in a 3D view gets the stub code.
///     Such an element is either view-specific — it exists only in its owner 2D view — or has no
///     bounding box in model coordinates, and Revit then has nothing to frame: «Show Elements» and
///     zoom cannot navigate to it (an empty curtain-wall panel behaves exactly like that).
/// </summary>
public static class EmptyElementRule
{
    /// <summary>Decides why the element gets the stub code.</summary>
    /// <param name="isViewSpecific">Whether the element lives only in its owner view.</param>
    /// <param name="hasModelBoundingBox">Whether the element has a bounding box in model coordinates.</param>
    /// <returns>The reason the element gets the stub code, or <see langword="null" /> when it is visible in 3D.</returns>
    public static EmptyElementReason? Evaluate(bool isViewSpecific, bool hasModelBoundingBox)
    {
        // Two inputs, one verdict: either the element is not a 3D-view element at all, or Revit has
        // no extents to zoom to. There is no other reason to mark a real model element.
        if (isViewSpecific) return EmptyElementReason.NotVisibleIn3D;
        if (!hasModelBoundingBox) return EmptyElementReason.NotVisibleIn3D;
        return null;
    }
}
