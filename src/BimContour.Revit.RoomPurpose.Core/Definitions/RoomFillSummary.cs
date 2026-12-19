using System;
using System.Collections.Generic;

namespace BimContour.Revit.RoomPurpose.Core.Definitions;

/// <summary>
///     The outcome of one fill run: the per-outcome counters and the result rows of the processed
///     elements.
/// </summary>
public sealed class RoomFillSummary
{
    public RoomFillSummary(
        int appliedCount,
        int unchangedCount,
        int missingParameterCount,
        int readOnlyCount,
        int failedCount,
        int excludedCount,
        bool documentSaved,
        IReadOnlyList<ElementResult> elements,
        int unmatchedCount = 0)
    {
        AppliedCount = appliedCount;
        UnchangedCount = unchangedCount;
        MissingParameterCount = missingParameterCount;
        ReadOnlyCount = readOnlyCount;
        FailedCount = failedCount;
        ExcludedCount = excludedCount;
        DocumentSaved = documentSaved;
        Elements = elements ?? throw new ArgumentNullException(nameof(elements));
        UnmatchedCount = unmatchedCount;
    }

    public int AppliedCount { get; }

    public int UnchangedCount { get; }

    public int MissingParameterCount { get; }

    public int ReadOnlyCount { get; }

    public int FailedCount { get; }

    /// <summary>Elements the door filter left out of the run; counted, not shown as rows.</summary>
    public int ExcludedCount { get; }

    /// <summary>Elements the single assignment rule did not match; counted, not shown as rows.</summary>
    public int UnmatchedCount { get; }

    public bool DocumentSaved { get; }

    public IReadOnlyList<ElementResult> Elements { get; }
}
