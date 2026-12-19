using System;
using BimContour.Revit.WallByFace.Core.Definitions;

namespace BimContour.Revit.WallByFace.Core.Offsetting;

/// <summary>
///     The parameters of one contour offset: the side and the way the distance is measured, plus the
///     explicit distance and the thickness of the new wall.
/// </summary>
public sealed class OffsetRequest
{
    /// <summary>Creates the request.</summary>
    /// <param name="direction">The side of the source contour the new contour is offset to.</param>
    /// <param name="mode">How the offset distance is measured.</param>
    /// <param name="distance">
    ///     The distance from the source wall axis, feet; used by <see cref="OffsetMode.Centerline" />
    ///     only and must be non-negative.
    /// </param>
    /// <param name="newWallThickness">
    ///     The full thickness of the new wall, feet; used by <see cref="OffsetMode.Flush" /> only.
    /// </param>
    public OffsetRequest(OffsetDirection direction, OffsetMode mode, double distance, double newWallThickness)
    {
        if (!Enum.IsDefined(typeof(OffsetDirection), direction))
            throw new ArgumentOutOfRangeException(nameof(direction));
        if (!Enum.IsDefined(typeof(OffsetMode), mode))
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (distance < 0.0 || double.IsNaN(distance) || double.IsInfinity(distance))
            throw new ArgumentOutOfRangeException(
                nameof(distance),
                "Расстояние смещения должно быть неотрицательным конечным числом.");
        if (newWallThickness < 0.0 || double.IsNaN(newWallThickness) || double.IsInfinity(newWallThickness))
            throw new ArgumentOutOfRangeException(
                nameof(newWallThickness),
                "Толщина новой стены должна быть неотрицательным конечным числом.");

        Direction = direction;
        Mode = mode;
        Distance = distance;
        NewWallThickness = newWallThickness;
    }

    /// <summary>The side of the source contour the new contour is offset to.</summary>
    public OffsetDirection Direction { get; }

    /// <summary>How the offset distance is measured.</summary>
    public OffsetMode Mode { get; }

    /// <summary>The distance from the source wall axis, feet; used by <see cref="OffsetMode.Centerline" />.</summary>
    public double Distance { get; }

    /// <summary>The full thickness of the new wall, feet; used by <see cref="OffsetMode.Flush" />.</summary>
    public double NewWallThickness { get; }

    /// <summary>
    ///     The signed offset of a wall of the given thickness, feet: positive moves the contour to the
    ///     left of its traversal direction (inside a counter-clockwise contour), negative to the right.
    /// </summary>
    /// <param name="sourceThickness">The thickness of the source wall, feet.</param>
    public double SignedDistanceFor(double sourceThickness)
    {
        var magnitude = Mode == OffsetMode.Flush
            ? (sourceThickness + NewWallThickness) / 2.0
            : Distance;

        return Direction == OffsetDirection.Inside ? magnitude : -magnitude;
    }
}
