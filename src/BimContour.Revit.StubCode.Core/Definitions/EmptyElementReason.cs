namespace BimContour.Revit.StubCode.Core.Definitions;

/// <summary>Why an element gets the stub code.</summary>
public enum EmptyElementReason
{
    /// <summary>
    ///     The element cannot be shown in a 3D view: it is view-specific (lives only in its own 2D
    ///     view) or has no bounding box in model coordinates, so there is nothing to navigate to.
    /// </summary>
    NotVisibleIn3D
}
