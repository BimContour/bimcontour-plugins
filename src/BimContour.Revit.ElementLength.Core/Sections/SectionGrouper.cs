using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ElementLength.Core.Sections;

/// <summary>
///     Groups section signatures by their <see cref="SectionGroupKey" /> and merges groups into
///     one («Объединить группы» in the UI). The output is ordered deterministically: by mean
///     width, height and area, then by the smallest member element id.
/// </summary>
public static class SectionGrouper
{
    /// <summary>Groups the signatures by key; every group holds the averages and the member ids.</summary>
    public static IReadOnlyList<SectionGroup> Group(IReadOnlyList<SectionSignature> signatures)
    {
        if (signatures is null) throw new ArgumentNullException(nameof(signatures));

        var buckets = new Dictionary<SectionGroupKey, List<SectionSignature>>();
        foreach (var signature in signatures)
        {
            var key = new SectionGroupKey(signature.WidthMm, signature.HeightMm, signature.AreaMm2);
            if (!buckets.TryGetValue(key, out var bucket))
                buckets[key] = bucket = new List<SectionSignature>();

            bucket.Add(signature);
        }

        var groups = new List<SectionGroup>(buckets.Count);
        foreach (var pair in buckets)
        {
            var bucket = pair.Value;
            var count = bucket.Count;
            double widthSum = 0.0;
            double heightSum = 0.0;
            double areaSum = 0.0;
            double volumeSum = 0.0;
            double lengthSum = 0.0;
            foreach (var signature in bucket)
            {
                widthSum += signature.WidthMm;
                heightSum += signature.HeightMm;
                areaSum += signature.AreaMm2;
                volumeSum += signature.VolumeMm3;
                lengthSum += signature.LengthMm;
            }

            var elementIds = bucket.Select(signature => signature.ElementId).OrderBy(id => id).ToList();
            groups.Add(new SectionGroup(pair.Key, widthSum / count, heightSum / count, areaSum / count, volumeSum, lengthSum, elementIds));
        }

        groups.Sort(Compare);
        return groups;
    }

    /// <summary>
    ///     Merges the groups into one, preserving their order. The merged key is recomputed from the
    ///     combined averages, so a merge never invents new grouping tolerances.
    /// </summary>
    public static SectionGroup Merge(IReadOnlyList<SectionGroup> groups)
    {
        if (groups is null) throw new ArgumentNullException(nameof(groups));
        if (groups.Count == 0) throw new ArgumentException("At least one group is required.", nameof(groups));

        var merged = groups[0];
        for (var index = 1; index < groups.Count; index++)
            merged = merged.MergeWith(groups[index]);

        return merged;
    }

    private static int Compare(SectionGroup left, SectionGroup right)
    {
        var byWidth = left.WidthMm.CompareTo(right.WidthMm);
        if (byWidth != 0) return byWidth;

        var byHeight = left.HeightMm.CompareTo(right.HeightMm);
        if (byHeight != 0) return byHeight;

        var byArea = left.AreaMm2.CompareTo(right.AreaMm2);
        if (byArea != 0) return byArea;

        var leftMinimum = left.ElementIds.Count == 0 ? long.MaxValue : left.ElementIds.Min();
        var rightMinimum = right.ElementIds.Count == 0 ? long.MaxValue : right.ElementIds.Min();
        return leftMinimum.CompareTo(rightMinimum);
    }
}
