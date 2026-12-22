namespace BimContour.Revit.CurtainWallRounding.Models;

/// <summary>Why the whole rounding run could not start or commit; the rows carry per-wall outcomes.</summary>
public enum RoundingRunIssue
{
    /// <summary>The run completed (or there was nothing eligible); row statuses hold the outcome.</summary>
    None,

    /// <summary>The document is open read-only.</summary>
    ReadOnlyDocument,

    /// <summary>The transaction failed or was rolled back by Revit; the attempted rows became errors.</summary>
    TransactionFailed
}

/// <summary>The result of one rounding run.</summary>
public sealed class RoundingRunResult
{
    /// <summary>Creates the result.</summary>
    /// <param name="issue">The run-level problem, or <see cref="RoundingRunIssue.None" />.</param>
    /// <param name="detail">The API detail of a failure, or <see langword="null" />.</param>
    public RoundingRunResult(RoundingRunIssue issue, string? detail = null)
    {
        Issue = issue;
        Detail = detail;
    }

    /// <summary>The run-level problem, or <see cref="RoundingRunIssue.None" />.</summary>
    public RoundingRunIssue Issue { get; }

    /// <summary>The API detail of the run-level failure, or <see langword="null" />.</summary>
    public string? Detail { get; }
}
