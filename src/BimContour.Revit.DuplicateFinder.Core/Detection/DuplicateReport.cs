using System;
using System.Collections.Generic;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     The outcome of one duplicate run: the groups of coincident or nested-code elements plus the
///     counters of what was checked and skipped. The window shows one results row per member of these
///     clusters.
/// </summary>
public sealed class DuplicateReport
{
    /// <summary>An empty run: nothing checked, nothing found.</summary>
    public static DuplicateReport Empty { get; } = new(Array.Empty<DuplicateCluster>(), 0, 0);

    /// <summary>Creates a report.</summary>
    /// <param name="clusters">The duplicate groups, numbered and ordered by the primary element id.</param>
    /// <param name="elementCount">The number of elements the run was given.</param>
    /// <param name="elementsWithoutGeometry">The number of elements skipped because they have no geometry.</param>
    public DuplicateReport(IReadOnlyList<DuplicateCluster> clusters, int elementCount, int elementsWithoutGeometry)
    {
        Clusters = clusters;
        ElementCount = elementCount;
        ElementsWithoutGeometry = elementsWithoutGeometry;

        var memberCount = 0;
        var nestedClusters = 0;
        foreach (var cluster in clusters)
        {
            memberCount += cluster.Members.Count;
            if (cluster.IsNested) nestedClusters++;
        }

        DuplicateCount = memberCount - clusters.Count;
        NestedClusterCount = nestedClusters;
    }

    /// <summary>The duplicate groups, numbered from 1 and ordered by the primary element id.</summary>
    public IReadOnlyList<DuplicateCluster> Clusters { get; }

    /// <summary>The number of elements the run was given.</summary>
    public int ElementCount { get; }

    /// <summary>The number of elements skipped because they have no measurable geometry.</summary>
    public int ElementsWithoutGeometry { get; }

    /// <summary>The number of duplicate groups.</summary>
    public int ClusterCount => Clusters.Count;

    /// <summary>How many of the groups are shared nested components duplicating their parent's code.</summary>
    public int NestedClusterCount { get; }

    /// <summary>The number of elements that duplicate another element — the superfluous elements.</summary>
    public int DuplicateCount { get; }
}
