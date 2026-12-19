using System;
using System.Collections.Generic;
using BimContour.Revit.DuplicateFinder.Core.Detection;

namespace BimContour.Revit.DuplicateFinder.Core.Deletion;

/// <summary>
///     Decides which elements of the selected results rows are deleted. The rule that keeps one
///     element of every duplicate pair in the model: a group is never deleted in full — when the
///     user selects every row of a group, its primary member is kept and only the other selected
///     members are deleted; when only a part of a group is selected, exactly those selected rows are
///     deleted. Ids that the running Revit version cannot address (non-positive on R22/R23) are
///     skipped, as is any id no longer present in the report.
/// </summary>
public static class DuplicateDeletionPlanner
{
    /// <summary>Builds the deletion plan for the selected rows of the report.</summary>
    /// <param name="report">The report the results table shows.</param>
    /// <param name="selectedIds">The element ids of the selected rows.</param>
    public static DuplicateDeletionPlan Plan(DuplicateReport report, IEnumerable<long> selectedIds)
    {
        if (report is null) throw new ArgumentNullException(nameof(report));
        if (selectedIds is null) throw new ArgumentNullException(nameof(selectedIds));

        var memberByElement = new Dictionary<long, DuplicateMember>();
        var clusterByElement = new Dictionary<long, DuplicateCluster>();
        foreach (var cluster in report.Clusters)
        {
            foreach (var member in cluster.Members)
            {
                var id = member.Element.ElementId;
                if (memberByElement.ContainsKey(id)) continue;

                memberByElement[id] = member;
                clusterByElement[id] = cluster;
            }
        }

        var uniqueSelected = new List<long>();
        var seen = new HashSet<long>();
        foreach (var id in selectedIds)
        {
            if (seen.Add(id)) uniqueSelected.Add(id);
        }

        var selectedByCluster = new Dictionary<DuplicateCluster, List<DuplicateMember>>();
        var skippedUnknown = 0;
        foreach (var id in uniqueSelected)
        {
            if (!memberByElement.TryGetValue(id, out var member)
                || !clusterByElement.TryGetValue(id, out var cluster))
            {
                skippedUnknown++;
                continue;
            }

            if (!selectedByCluster.TryGetValue(cluster, out var selected))
            {
                selected = new List<DuplicateMember>();
                selectedByCluster[cluster] = selected;
            }

            selected.Add(member);
        }

        var skippedPrimary = 0;
        var skippedUnreadable = 0;
        var deleteSet = new HashSet<long>();
        foreach (var pair in selectedByCluster)
        {
            var cluster = pair.Key;
            var selected = pair.Value;
            var wholeGroupSelected = selected.Count == cluster.Members.Count;

            foreach (var member in selected)
            {
                // Never delete the last element of a group: when every row of the group is
                // selected, the primary element stays in the model.
                if (wholeGroupSelected && member.IsPrimary)
                {
                    skippedPrimary++;
                    continue;
                }

                var id = member.Element.ElementId;
                if (id <= 0)
                {
                    skippedUnreadable++;
                    continue;
                }

                deleteSet.Add(id);
            }
        }

        var deleteIds = new List<long>();
        foreach (var id in uniqueSelected)
        {
            if (deleteSet.Contains(id)) deleteIds.Add(id);
        }

        return new DuplicateDeletionPlan(deleteIds, skippedPrimary, skippedUnreadable, skippedUnknown);
    }

    /// <summary>
    ///     Builds the report that remains after the given elements were deleted: the deleted members
    ///     are removed from their groups, a group with fewer than two remaining members is no longer a
    ///     duplicate and disappears, and the surviving groups are renumbered from 1. If a primary
    ///     element itself was deleted (selected alone), the first surviving member becomes the group's
    ///     primary.
    /// </summary>
    /// <param name="report">The report before the deletion.</param>
    /// <param name="deletedIds">The element ids that were actually deleted in the document.</param>
    public static DuplicateReport RemoveDeleted(DuplicateReport report, IEnumerable<long> deletedIds)
    {
        if (report is null) throw new ArgumentNullException(nameof(report));
        if (deletedIds is null) throw new ArgumentNullException(nameof(deletedIds));

        var deleted = new HashSet<long>(deletedIds);
        if (deleted.Count == 0) return report;

        var clusters = new List<DuplicateCluster>();
        var number = 1;
        var changed = false;
        foreach (var cluster in report.Clusters)
        {
            var survivors = new List<DuplicateMember>(cluster.Members.Count);
            foreach (var member in cluster.Members)
            {
                if (deleted.Contains(member.Element.ElementId))
                {
                    changed = true;
                    continue;
                }

                survivors.Add(member);
            }

            if (survivors.Count < 2) continue;

            if (survivors[0].IsPrimary)
            {
                clusters.Add(new DuplicateCluster(number++, cluster.Primary, survivors, cluster.Kind));
                continue;
            }

            var reordered = new List<DuplicateMember>(survivors.Count);
            for (var index = 0; index < survivors.Count; index++)
            {
                var member = survivors[index];
                reordered.Add(index == 0
                    ? new DuplicateMember(member.Element, true, 0, 0, 100)
                    : new DuplicateMember(
                        member.Element,
                        false,
                        member.CenterDeviationMm,
                        member.SizeDeviationMm,
                        member.OverlapPercent));
            }

            clusters.Add(new DuplicateCluster(number++, reordered[0].Element, reordered, cluster.Kind));
        }

        return changed
            ? new DuplicateReport(clusters, report.ElementCount, report.ElementsWithoutGeometry)
            : report;
    }
}
