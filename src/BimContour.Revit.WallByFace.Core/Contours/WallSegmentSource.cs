using System;
using BimContour.Revit.WallByFace.Core.Geometry;

namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>
///     One source wall of the contour: its plan axis and the thickness the offset is measured from.
/// </summary>
public sealed class WallSegmentSource
{
    /// <summary>Creates the source wall.</summary>
    /// <param name="wallId">The Revit element id of the wall; used to report rows and problems.</param>
    /// <param name="curve">The plan axis of the wall, feet.</param>
    /// <param name="thickness">The wall thickness, feet.</param>
    /// <param name="levelId">The base level id of the wall; all contour walls must share it.</param>
    public WallSegmentSource(long wallId, PlanCurve curve, double thickness, long levelId)
    {
        if (curve is null) throw new ArgumentNullException(nameof(curve));
        if (thickness < 0.0 || double.IsNaN(thickness) || double.IsInfinity(thickness))
            throw new ArgumentOutOfRangeException(nameof(thickness), "Толщина стены должна быть неотрицательным конечным числом.");

        WallId = wallId;
        Curve = curve;
        Thickness = thickness;
        LevelId = levelId;
    }

    /// <summary>The Revit element id of the wall.</summary>
    public long WallId { get; }

    /// <summary>The plan axis of the wall as read from Revit, feet.</summary>
    public PlanCurve Curve { get; }

    /// <summary>The wall thickness, feet.</summary>
    public double Thickness { get; }

    /// <summary>The base level id of the wall.</summary>
    public long LevelId { get; }
}
