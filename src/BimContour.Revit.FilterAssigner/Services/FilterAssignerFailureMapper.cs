using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.FilterAssigner.Services;

/// <summary>
///     Maps the failures Revit raises when the assignment transaction commits onto the result rows:
///     an error turns the row into Failed and replaces the status, a warning only appends its
///     description to the reason — the status stays. Rows with no matching failure pass through.
/// </summary>
internal static class FilterAssignerFailureMapper
{
    /// <summary>
    ///     Maps the collected failures onto the rows by element id. Rows keep their own reason first;
    ///     Revit texts are appended after it.
    /// </summary>
    public static List<AssignmentResultRow> Map(
        List<AssignmentResultRow> rows,
        IReadOnlyList<CollectedFailure> failures,
        IReadOnlyDictionary<long, long>? typeIdByElementId = null)
    {
        if (failures.Count == 0) return rows;

        var byElementId = new Dictionary<long, List<CollectedFailure>>();
        foreach (var failure in failures)
        {
            if (!byElementId.TryGetValue(failure.ElementId, out var bucket))
                byElementId[failure.ElementId] = bucket = new List<CollectedFailure>();
            bucket.Add(failure);
        }

        var mapped = new List<AssignmentResultRow>(rows.Count);
        foreach (var row in rows)
        {
            var matched = new List<CollectedFailure>();
            if (byElementId.TryGetValue(row.ElementId, out var direct)) matched.AddRange(direct);

            // A type write is reported by Revit against the type element, not the instance: match the
            // group's rows by their type id as well.
            if (typeIdByElementId is not null
                && typeIdByElementId.TryGetValue(row.ElementId, out var typeId)
                && typeId != row.ElementId
                && byElementId.TryGetValue(typeId, out var throughType))
            {
                matched.AddRange(throughType);
            }

            if (matched.Count == 0)
            {
                mapped.Add(row);
                continue;
            }

            var errors = matched.Where(failure => failure.Severity != FailureSeverity.Warning).ToList();
            var reason = FailureCollector.AppendReason(
                row.Reason,
                string.Join("; ", (errors.Count > 0 ? errors : matched)
                    .Select(failure => failure.DescriptionText)
                    .Distinct(StringComparer.Ordinal)));
            var status = errors.Count > 0 ? AssignmentStatus.Failed : row.Status;

            mapped.Add(new AssignmentResultRow(
                row.ElementId,
                row.Category,
                row.ElementName,
                row.ParameterName,
                status,
                reason));
        }

        return mapped;
    }
}
