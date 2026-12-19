using System;
using BimContour.Revit.WallByFace.Core.Results;

namespace BimContour.Revit.WallByFace.Core.Contours;

/// <summary>
///     One problem of the contour build: a wall that cannot take part in a contour, and the reason.
/// </summary>
public sealed class ContourIssue
{
    /// <summary>Creates the issue.</summary>
    /// <param name="kind">The problem kind.</param>
    /// <param name="wallId">The wall the problem belongs to; <see langword="null" /> for a general issue.</param>
    /// <param name="message">The user-facing message; an empty value falls back to the kind text.</param>
    public ContourIssue(ContourIssueKind kind, long? wallId = null, string? message = null)
    {
        Kind = kind;
        WallId = wallId;
        Message = string.IsNullOrWhiteSpace(message) ? ContourText.Issue(kind) : message!;
    }

    /// <summary>The problem kind.</summary>
    public ContourIssueKind Kind { get; }

    /// <summary>The wall the problem belongs to; <see langword="null" /> for a general issue.</summary>
    public long? WallId { get; }

    /// <summary>The user-facing message of the problem.</summary>
    public string Message { get; }
}
