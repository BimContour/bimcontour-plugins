using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.FilterAssigner.Core.Definitions;

/// <summary>
///     The result of an applied configuration: every computed row plus summary counts.
/// </summary>
public sealed class AssignmentResult
{
    public AssignmentResult(IReadOnlyList<AssignmentResultRow> rows, int totalMatched, int excludedCount)
    {
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        TotalMatched = totalMatched;
        ExcludedCount = excludedCount;
    }

    public IReadOnlyList<AssignmentResultRow> Rows { get; }

    /// <summary>The number of elements the filter matched before exclusions.</summary>
    public int TotalMatched { get; }

    /// <summary>The number of elements skipped by the excluded categories.</summary>
    public int ExcludedCount { get; }

    public int AppliedCount => Count(AssignmentStatus.Applied);

    public int ConvertedCount => Count(AssignmentStatus.Converted);

    public int UnchangedCount => Count(AssignmentStatus.Unchanged);

    public int WrittenToTypeCount => Count(AssignmentStatus.WrittenToType);

    public int MissingParameterCount => Count(AssignmentStatus.MissingParameter);

    public int ReadOnlyCount => Count(AssignmentStatus.ReadOnly);

    public int FailedCount => Count(AssignmentStatus.Failed);

    private int Count(AssignmentStatus status) => Rows.Count(row => row.Status == status);
}
