namespace BimContour.Revit.PanelToWall.Models;

/// <summary>The document-level outcome of a run; per-row problems live on the rows.</summary>
public enum PanelToWallIssue
{
    /// <summary>No document-level problem; per-row statuses hold the outcome.</summary>
    None,

    /// <summary>The document is open read-only.</summary>
    ReadOnlyDocument
}

/// <summary>The document-level result of replacing the selected rows.</summary>
public sealed class PanelToWallResult
{
    /// <summary>Creates the result.</summary>
    /// <param name="issue">The document-level issue.</param>
    /// <param name="detail">The detail message, or an empty string.</param>
    public PanelToWallResult(PanelToWallIssue issue, string detail = "")
    {
        Issue = issue;
        Detail = detail ?? string.Empty;
    }

    /// <summary>The document-level issue.</summary>
    public PanelToWallIssue Issue { get; }

    /// <summary>The detail message, or an empty string.</summary>
    public string Detail { get; }
}
