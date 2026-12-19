using System;
using System.Collections.Generic;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     The outcome of one fill run: the per-outcome counters and the result rows of the processed
///     elements.
/// </summary>
public sealed class SectionFillSummary
{
    public SectionFillSummary(
        int appliedCount,
        int convertedCount,
        int unchangedCount,
        int multipleFormsResolvedCount,
        int missingParameterCount,
        int readOnlyCount,
        int failedCount,
        int notInAnyFormCount,
        int excludedCount,
        int missingFormCount,
        bool documentSaved,
        IReadOnlyList<ElementResult> elements)
    {
        AppliedCount = appliedCount;
        ConvertedCount = convertedCount;
        UnchangedCount = unchangedCount;
        MultipleFormsResolvedCount = multipleFormsResolvedCount;
        MissingParameterCount = missingParameterCount;
        ReadOnlyCount = readOnlyCount;
        FailedCount = failedCount;
        NotInAnyFormCount = notInAnyFormCount;
        ExcludedCount = excludedCount;
        MissingFormCount = missingFormCount;
        DocumentSaved = documentSaved;
        Elements = elements ?? throw new ArgumentNullException(nameof(elements));
    }

    public int AppliedCount { get; }

    public int ConvertedCount { get; }

    public int UnchangedCount { get; }

    /// <summary>
    ///     Elements that lie inside several included forms; the fill picks the lower form for them,
    ///     and the result row's reason names the claiming forms and the choice. Counted whether or
    ///     not the write itself succeeded, so the number stays diagnostic.
    /// </summary>
    public int MultipleFormsResolvedCount { get; }

    public int MissingParameterCount { get; }

    public int ReadOnlyCount { get; }

    public int FailedCount { get; }

    /// <summary>Elements that lie inside no included form; counted, not shown as rows.</summary>
    public int NotInAnyFormCount { get; }

    /// <summary>Elements of the noise categories (links, grids, levels, imports), always skipped.</summary>
    public int ExcludedCount { get; }

    /// <summary>Included assignments whose form element no longer exists in the document.</summary>
    public int MissingFormCount { get; }

    public bool DocumentSaved { get; }

    public IReadOnlyList<ElementResult> Elements { get; }
}
