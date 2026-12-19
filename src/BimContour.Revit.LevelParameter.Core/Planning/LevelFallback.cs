using System;
using System.Collections.Generic;

namespace BimContour.Revit.LevelParameter.Core.Planning;

/// <summary>
///     Resolves the configured level that receives an element whose height band belongs to a level
///     outside the fill: the nearest configured level below that band.
/// </summary>
/// <remarks>
///     A level without a value in the fill is usually an auxiliary datum (a stair-landing level, a
///     technical level) that lies inside the storey below it; the element belongs to that storey, not
///     to nothing.
/// </remarks>
public static class LevelFallback
{
    /// <summary>
    ///     Returns the key of the configured level the band is assigned to: the band's own level when
    ///     it is configured, otherwise the nearest configured level below it.
    /// </summary>
    /// <param name="bandKey">The key of the level whose height band holds the element.</param>
    /// <param name="orderedLevels">The document levels ascending by elevation.</param>
    /// <param name="configuredKeys">The keys of the levels included in the fill.</param>
    /// <returns>
    ///     The key of a configured level, or <see langword="null" /> when the band's level and every
    ///     level below it are outside the fill.
    /// </returns>
    public static string? Resolve(
        string bandKey,
        IReadOnlyList<LevelElevation> orderedLevels,
        ISet<string> configuredKeys)
    {
        if (orderedLevels is null) throw new ArgumentNullException(nameof(orderedLevels));
        if (configuredKeys is null) throw new ArgumentNullException(nameof(configuredKeys));
        if (string.IsNullOrEmpty(bandKey)) return null;

        var bandIndex = IndexOf(orderedLevels, bandKey);
        if (bandIndex < 0) return null;

        for (var index = bandIndex; index >= 0; index--)
        {
            var candidateKey = orderedLevels[index].Key;
            if (configuredKeys.Contains(candidateKey)) return candidateKey;
        }

        return null;
    }

    private static int IndexOf(IReadOnlyList<LevelElevation> orderedLevels, string key)
    {
        for (var index = 0; index < orderedLevels.Count; index++)
        {
            if (string.Equals(orderedLevels[index].Key, key, StringComparison.Ordinal)) return index;
        }

        return -1;
    }
}
