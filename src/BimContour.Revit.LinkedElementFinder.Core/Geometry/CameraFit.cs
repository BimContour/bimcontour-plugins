using System;

namespace BimContour.Revit.LinkedElementFinder.Core.Geometry;

/// <summary>
///     Places the 3D view camera so the found element fills the view: the eye sits on the current
///     view direction at a distance proportional to the element's box diagonal.
/// </summary>
public static class CameraFit
{
    /// <summary>
    ///     Computes the eye point for an orthographic 3D view.
    /// </summary>
    /// <param name="targetBounds">The section box the view is looking at, in host coordinates.</param>
    /// <param name="forward">The view's forward direction (eye → target), normalized by the caller.</param>
    /// <param name="up">The view's up direction; returned untouched, the caller keeps its own.</param>
    /// <param name="distanceFactor">Distance as a multiple of the box diagonal; 1.25 keeps the whole box in frame.</param>
    /// <returns>
    ///     The eye point, or <see cref="Point3.All" /> zero when the box is empty or the direction is
    ///     unusable — the caller then leaves the camera alone.
    /// </returns>
    public static Point3 ComputeEye(Bounds3 targetBounds, Point3 forward, Point3 up, double distanceFactor)
    {
        if (targetBounds.IsEmpty) return Point3.All(0);

        var direction = forward.Normalized();
        if (direction.Length <= 1e-9) return Point3.All(0);

        var factor = distanceFactor > 0 ? distanceFactor : 1.25;
        var distance = Math.Max(targetBounds.Diagonal * factor, 1.0);
        return targetBounds.Center - direction * distance;
    }
}
