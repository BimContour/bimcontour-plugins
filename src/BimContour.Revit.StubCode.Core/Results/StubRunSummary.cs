using System;
using System.Collections.Generic;
using BimContour.Revit.StubCode.Core.Planning;

namespace BimContour.Revit.StubCode.Core.Results;

/// <summary>
///     The counters of a run: what the scan found, what the plan decided and what the write returned.
///     Computed once when the run result is built, so the summary line and the dashboard read them in
///     O(1).
/// </summary>
public sealed class StubRunSummary
{
    private StubRunSummary(
        int elementsScanned,
        int elementsWithoutType,
        int elementsWithoutParameter,
        int elementsUnreadable,
        int elements,
        int types,
        int writtenTypes,
        int overwrittenTypes,
        int failedTypes,
        int writtenElements,
        int overwrittenElements,
        int unchangedElements,
        int keepExistingElements,
        int readOnlyElements,
        int missingParameterElements,
        int failedElements)
    {
        ElementsScanned = elementsScanned;
        ElementsWithoutType = elementsWithoutType;
        ElementsWithoutParameter = elementsWithoutParameter;
        ElementsUnreadable = elementsUnreadable;
        Elements = elements;
        Types = types;
        WrittenTypes = writtenTypes;
        OverwrittenTypes = overwrittenTypes;
        FailedTypes = failedTypes;
        WrittenElements = writtenElements;
        OverwrittenElements = overwrittenElements;
        UnchangedElements = unchangedElements;
        KeepExistingElements = keepExistingElements;
        ReadOnlyElements = readOnlyElements;
        MissingParameterElements = missingParameterElements;
        FailedElements = failedElements;
    }

    /// <summary>The total number of elements the scan looked at.</summary>
    public int ElementsScanned { get; }

    /// <summary>The number of elements without a type.</summary>
    public int ElementsWithoutType { get; }

    /// <summary>The number of elements whose type has no code parameter.</summary>
    public int ElementsWithoutParameter { get; }

    /// <summary>The number of elements whose geometry could not be read.</summary>
    public int ElementsUnreadable { get; }

    /// <summary>The number of result rows, i.e. of planned elements.</summary>
    public int Elements { get; }

    /// <summary>The number of distinct element types among the planned elements.</summary>
    public int Types { get; }

    /// <summary>The number of distinct types whose parameter received the code.</summary>
    public int WrittenTypes { get; }

    /// <summary>The number of distinct types whose parameter was overwritten.</summary>
    public int OverwrittenTypes { get; }

    /// <summary>The number of distinct types that failed to be written.</summary>
    public int FailedTypes { get; }

    /// <summary>The number of elements whose parameter received the code.</summary>
    public int WrittenElements { get; }

    /// <summary>The number of elements whose parameter was overwritten.</summary>
    public int OverwrittenElements { get; }

    /// <summary>The number of elements whose parameter already held the stub code.</summary>
    public int UnchangedElements { get; }

    /// <summary>The number of elements whose parameter held another code and was kept.</summary>
    public int KeepExistingElements { get; }

    /// <summary>The number of elements whose type parameter is read-only.</summary>
    public int ReadOnlyElements { get; }

    /// <summary>The number of elements whose type has no code parameter.</summary>
    public int MissingParameterElements { get; }

    /// <summary>The number of elements whose write failed.</summary>
    public int FailedElements { get; }

    /// <summary>Whether the run left anything for the user to review: a failure, a read-only or a missing parameter.</summary>
    public bool HasProblems => FailedElements > 0 || ReadOnlyElements > 0 || MissingParameterElements > 0;

    /// <summary>Builds the summary of the run.</summary>
    /// <param name="plan">The plan that was executed.</param>
    /// <param name="rows">The result rows of the run.</param>
    /// <returns>The summary of the run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan" /> or <paramref name="rows" /> is <see langword="null" />.</exception>
    public static StubRunSummary From(StubCodePlan plan, IReadOnlyList<StubResultRow> rows)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if (rows is null) throw new ArgumentNullException(nameof(rows));

        var writtenTypes = new HashSet<long>();
        var overwrittenTypes = new HashSet<long>();
        var failedTypes = new HashSet<long>();
        var writtenElements = 0;
        var overwrittenElements = 0;
        var unchangedElements = 0;
        var keepExistingElements = 0;
        var readOnlyElements = 0;
        var missingParameterElements = 0;
        var failedElements = 0;

        foreach (var row in rows)
        {
            var typeId = row.Row.Candidate.TypeId;
            switch (row.Status)
            {
                case StubResultStatus.Written:
                    writtenElements++;
                    writtenTypes.Add(typeId);
                    break;
                case StubResultStatus.Overwritten:
                    overwrittenElements++;
                    overwrittenTypes.Add(typeId);
                    break;
                case StubResultStatus.Unchanged:
                    unchangedElements++;
                    break;
                case StubResultStatus.KeepExisting:
                    keepExistingElements++;
                    break;
                case StubResultStatus.ReadOnly:
                    readOnlyElements++;
                    break;
                case StubResultStatus.MissingParameter:
                    missingParameterElements++;
                    break;
                case StubResultStatus.Failed:
                    failedElements++;
                    failedTypes.Add(typeId);
                    break;
            }
        }

        return new StubRunSummary(
            plan.Scan.ElementsScanned,
            plan.Scan.ElementsWithoutType,
            plan.Scan.ElementsWithoutParameter,
            plan.Scan.ElementsUnreadable,
            rows.Count,
            plan.Types,
            writtenTypes.Count,
            overwrittenTypes.Count,
            failedTypes.Count,
            writtenElements,
            overwrittenElements,
            unchangedElements,
            keepExistingElements,
            readOnlyElements,
            missingParameterElements,
            failedElements);
    }
}
