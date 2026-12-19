using System;
using System.Collections.Generic;
using BimContour.Revit.StubCode.Core.Planning;

namespace BimContour.Revit.StubCode.Core.Results;

/// <summary>The finished run: the plan, the result rows and their summary.</summary>
public sealed class StubRunResult
{
    private StubRunResult(StubCodePlan plan, IReadOnlyList<StubResultRow> rows, StubRunSummary summary)
    {
        Plan = plan;
        Rows = rows;
        Summary = summary;
    }

    /// <summary>The plan that was executed.</summary>
    public StubCodePlan Plan { get; }

    /// <summary>The result rows, one per planned element.</summary>
    public IReadOnlyList<StubResultRow> Rows { get; }

    /// <summary>The counters of the run.</summary>
    public StubRunSummary Summary { get; }

    /// <summary>Creates the run result from the plan and the result rows.</summary>
    /// <param name="plan">The plan that was executed.</param>
    /// <param name="rows">The result rows of the run.</param>
    /// <returns>The run result with the summary computed from the rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan" /> or <paramref name="rows" /> is <see langword="null" />.</exception>
    public static StubRunResult From(StubCodePlan plan, IReadOnlyList<StubResultRow> rows)
    {
        if (plan is null) throw new ArgumentNullException(nameof(plan));
        if (rows is null) throw new ArgumentNullException(nameof(rows));

        return new StubRunResult(plan, rows, StubRunSummary.From(plan, rows));
    }
}
