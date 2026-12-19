namespace BimContour.Revit.RailingFlip.Models;

/// <summary>Why the whole turn run could not start or commit; the rows carry per-railing outcomes.</summary>
public enum RailingFlipIssue
{
    /// <summary>The run completed (or there was nothing eligible to turn); row statuses hold the outcome.</summary>
    None,

    /// <summary>The document is open read-only.</summary>
    ReadOnlyDocument,

    /// <summary>The turn transaction failed or was rolled back by Revit; the attempted rows became errors.</summary>
    TransactionFailed
}

/// <summary>
///     The result of one turn run: a run-level problem that stopped the run, or nothing when the
///     per-row statuses in <see cref="RailingRow" /> are the whole outcome. The detail is the API
///     message of the failure and stays in its own language.
/// </summary>
public sealed class RailingFlipResult
{
    /// <summary>Creates the result.</summary>
    /// <param name="issue">The run-level problem, or <see cref="RailingFlipIssue.None" />.</param>
    /// <param name="detail">The API detail of the failure, or <see langword="null" />.</param>
    public RailingFlipResult(RailingFlipIssue issue, string? detail = null)
    {
        Issue = issue;
        Detail = detail;
    }

    /// <summary>The run-level problem, or <see cref="RailingFlipIssue.None" />.</summary>
    public RailingFlipIssue Issue { get; }

    /// <summary>The API detail of the run-level failure, or <see langword="null" />.</summary>
    public string? Detail { get; }
}
