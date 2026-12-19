using System;
using System.Collections.Generic;
using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.Core.Planning;

/// <summary>
///     Picks the form whose name is written when an element lies in several forms: the form sitting
///     below the others wins — its geometry starts at the lowest elevation. Equal elevations compare
///     exactly (forms built on one level produce identical coordinates) and keep the first form, so
///     the choice follows the form table order.
/// </summary>
public static class LowerFormSelector
{
    /// <summary>
    ///     Returns the index of the candidate with the lowest elevation; the first candidate wins
    ///     when elevations tie.
    /// </summary>
    /// <exception cref="ArgumentNullException">When <paramref name="candidates" /> is null.</exception>
    /// <exception cref="ArgumentException">When <paramref name="candidates" /> is empty.</exception>
    public static int SelectLowest(IReadOnlyList<FormCandidate> candidates)
    {
        if (candidates is null) throw new ArgumentNullException(nameof(candidates));
        if (candidates.Count == 0) throw new ArgumentException("At least one candidate is required.", nameof(candidates));

        var selected = 0;
        for (var index = 1; index < candidates.Count; index++)
        {
            if (candidates[index].LowestElevation < candidates[selected].LowestElevation)
                selected = index;
        }

        return selected;
    }
}
