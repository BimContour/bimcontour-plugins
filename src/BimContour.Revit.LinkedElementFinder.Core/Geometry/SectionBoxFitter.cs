using System.Collections.Generic;

namespace BimContour.Revit.LinkedElementFinder.Core.Geometry;

/// <summary>
///     Builds the section box of the «Поиск в связях» 3D view from the found elements' boxes.
/// </summary>
public static class SectionBoxFitter
{
    /// <summary>
    ///     Fits the section box: padding on each side, then a minimum extent per axis so a point-like
    ///     element (a MEP fitting, a room with no geometry) still gives a usable box.
    /// </summary>
    /// <param name="elementBounds">The element box in host coordinates.</param>
    /// <param name="padding">The padding added on every side, in internal units (feet).</param>
    /// <param name="minimumExtent">The minimum box size per axis, in internal units (feet).</param>
    public static Bounds3 Fit(Bounds3 elementBounds, double padding, double minimumExtent)
    {
        if (elementBounds.IsEmpty) return elementBounds;

        return elementBounds.Padded(padding, padding, padding).WithMinimumExtent(minimumExtent);
    }

    /// <summary>
    ///     The smallest box containing every non-empty input; <see cref="Bounds3.Empty" /> when there is
    ///     no usable box at all.
    /// </summary>
    public static Bounds3 Union(IEnumerable<Bounds3> boxes)
    {
        var result = Bounds3.Empty;
        foreach (var box in boxes)
        {
            if (box.IsEmpty) continue;
            result = result.Union(box);
        }

        return result;
    }
}
