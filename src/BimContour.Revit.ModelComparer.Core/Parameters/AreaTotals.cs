using System;
using System.Collections.Generic;
using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     The area totals of the matched room pairs of both model versions: the sums in square meters,
///     their difference and the pair counters. The parameters tab prints the totals under the table
///     for the selected code and for the rooms item.
/// </summary>
public sealed class AreaTotals
{
    private AreaTotals(
        int roomCount,
        int originalRoomCount,
        int modifiedRoomCount,
        double originalSquareMeters,
        double modifiedSquareMeters)
    {
        RoomCount = roomCount;
        OriginalRoomCount = originalRoomCount;
        ModifiedRoomCount = modifiedRoomCount;
        OriginalSquareMeters = originalSquareMeters;
        ModifiedSquareMeters = modifiedSquareMeters;
        DifferenceSquareMeters = modifiedSquareMeters - originalSquareMeters;
        HasValues = originalRoomCount > 0 || modifiedRoomCount > 0;
    }

    /// <summary>
    ///     Sums the room areas of the matched pairs. Only a pair with a room on at least one side is
    ///     taken into account; the area of each side is looked up by that side's element id. A missing
    ///     area contributes zero and is not counted, so <see cref="HasValues" /> stays
    ///     <see langword="false" /> when no area was read at all.
    /// </summary>
    /// <param name="pairs">The matched pairs, rooms and non-rooms mixed.</param>
    /// <param name="originalSquareMeters">The room areas of the old model in m², keyed by element id.</param>
    /// <param name="modifiedSquareMeters">The room areas of the new model in m², keyed by element id.</param>
    /// <returns>The totals of the room pairs; all counters and sums are zero for no room pairs.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null" />.</exception>
    public static AreaTotals Sum(
        IReadOnlyList<MatchedElementPair> pairs,
        IReadOnlyDictionary<long, double> originalSquareMeters,
        IReadOnlyDictionary<long, double> modifiedSquareMeters)
    {
        if (pairs is null) throw new ArgumentNullException(nameof(pairs));
        if (originalSquareMeters is null) throw new ArgumentNullException(nameof(originalSquareMeters));
        if (modifiedSquareMeters is null) throw new ArgumentNullException(nameof(modifiedSquareMeters));

        var roomCount = 0;
        var originalRoomCount = 0;
        var modifiedRoomCount = 0;
        var originalSum = 0.0;
        var modifiedSum = 0.0;

        foreach (var pair in pairs)
        {
            if (!pair.Original.IsRoom && !pair.Modified.IsRoom) continue;

            roomCount++;

            if (originalSquareMeters.TryGetValue(pair.OriginalElementId, out var originalArea))
            {
                originalRoomCount++;
                originalSum += originalArea;
            }

            if (modifiedSquareMeters.TryGetValue(pair.ModifiedElementId, out var modifiedArea))
            {
                modifiedRoomCount++;
                modifiedSum += modifiedArea;
            }
        }

        return new AreaTotals(roomCount, originalRoomCount, modifiedRoomCount, originalSum, modifiedSum);
    }

    /// <summary>The pairs that have a room on at least one side.</summary>
    public int RoomCount { get; }

    /// <summary>The room pairs whose old-model area was read.</summary>
    public int OriginalRoomCount { get; }

    /// <summary>The room pairs whose new-model area was read.</summary>
    public int ModifiedRoomCount { get; }

    /// <summary>The sum of the old-model room areas in m²; zero when no area was read.</summary>
    public double OriginalSquareMeters { get; }

    /// <summary>The sum of the new-model room areas in m²; zero when no area was read.</summary>
    public double ModifiedSquareMeters { get; }

    /// <summary>The new-model sum minus the old-model sum in m².</summary>
    public double DifferenceSquareMeters { get; }

    /// <summary>Whether at least one room area was read.</summary>
    public bool HasValues { get; }
}
