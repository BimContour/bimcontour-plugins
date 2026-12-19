using System;
using System.Collections.Generic;

namespace BimContour.Revit.LevelParameter.Core.Planning;

/// <summary>
///     Assigns an elevation to the level whose height band it falls into, so an element receives the
///     value of the floor its geometry actually sits on. The model's own level association is not
///     authoritative here: MEP elements (pipes, ducts, fittings) are often drawn with a reference
///     level set to a different floor, and filling by association writes the wrong value on them.
///     Spatial elements (rooms) are the exception — their association decides in the Revit layer
///     before geometry is consulted.
/// </summary>
/// <remarks>
///     The band of level <c>i</c> spans <c>[elevation[i] − tolerance, elevation[i+1] − tolerance)</c>;
///     the last level extends to +∞ and values below the first level's band belong to the first
///     level. The tolerance keeps elements placed a few centimeters below a level's datum (fixtures
///     sitting on the slab) on that level instead of dropping them into the band below.
///     <see cref="KeyForSpan" /> extends the rule to elements whose height crosses a band boundary:
///     such an element goes to the band containing the larger part of its height.
///     Elevations and the elevation being assigned must be in one coordinate space — the caller takes
///     level datums in the same coordinates as the element geometry (model coordinates,
///     <c>Level.ProjectElevation</c> in the Revit layer), never project coordinates measured from the
///     project base point.
/// </remarks>
public static class LevelBand
{
    /// <summary>
    ///     Returns the key of the level whose band contains the elevation, or <see langword="null" />
    ///     when no levels are supplied.
    /// </summary>
    /// <param name="elevation">The elevation to assign, in the same units as the level elevations.</param>
    /// <param name="orderedLevels">The levels ascending by elevation.</param>
    /// <param name="tolerance">How far below a level's datum an elevation still belongs to that level.</param>
    public static string? KeyFor(double elevation, IReadOnlyList<LevelElevation> orderedLevels, double tolerance)
    {
        if (orderedLevels is null) throw new ArgumentNullException(nameof(orderedLevels));
        if (orderedLevels.Count == 0) return null;

        // Below the first band everything belongs to the lowest level.
        if (elevation < orderedLevels[0].Elevation - tolerance) return orderedLevels[0].Key;

        for (var i = 0; i < orderedLevels.Count; i++)
        {
            var floor = orderedLevels[i].Elevation - tolerance;
            var ceiling = i + 1 < orderedLevels.Count
                ? orderedLevels[i + 1].Elevation - tolerance
                : double.PositiveInfinity;

            if (elevation >= floor && elevation < ceiling) return orderedLevels[i].Key;
        }

        return orderedLevels[orderedLevels.Count - 1].Key;
    }

    /// <summary>
    ///     Returns the key of the level whose band contains the larger part of the <paramref name="bottom" />
    ///     to <paramref name="top" /> span, so an element whose height crosses a band boundary goes to
    ///     the level its geometry mostly sits on rather than the one its bottom edge touches. A span
    ///     with no positive overlap (zero height exactly on a boundary) falls back to
    ///     <see cref="KeyFor" /> with <paramref name="bottom" />.
    /// </summary>
    /// <param name="bottom">The bottom of the element's height span, in level elevation units.</param>
    /// <param name="top">The top of the element's height span, in level elevation units.</param>
    /// <param name="orderedLevels">The levels ascending by elevation.</param>
    /// <param name="tolerance">How far below a level's datum an elevation still belongs to that level.</param>
    /// <returns>The level key, or <see langword="null" /> when no levels are supplied.</returns>
    public static string? KeyForSpan(double bottom, double top, IReadOnlyList<LevelElevation> orderedLevels, double tolerance)
    {
        if (orderedLevels is null) throw new ArgumentNullException(nameof(orderedLevels));
        if (orderedLevels.Count == 0) return null;

        // A span entirely below the first band belongs to the lowest level, like a point below it.
        if (top < orderedLevels[0].Elevation - tolerance) return orderedLevels[0].Key;

        string? bestKey = null;
        var bestOverlap = 0.0;
        for (var i = 0; i < orderedLevels.Count; i++)
        {
            var floor = orderedLevels[i].Elevation - tolerance;
            var ceiling = i + 1 < orderedLevels.Count
                ? orderedLevels[i + 1].Elevation - tolerance
                : double.PositiveInfinity;

            var overlap = Math.Min(top, ceiling) - Math.Max(bottom, floor);
            if (overlap <= 0) continue;

            // Strict comparison keeps the first (lower) band when two overlaps are equal.
            if (overlap > bestOverlap)
            {
                bestOverlap = overlap;
                bestKey = orderedLevels[i].Key;
            }
        }

        return bestKey ?? KeyFor(bottom, orderedLevels, tolerance);
    }
}
