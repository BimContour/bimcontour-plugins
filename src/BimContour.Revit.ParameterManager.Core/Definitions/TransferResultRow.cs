using System;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A single row of a transfer result: the source/target element pair and parameter of one
///     transfer step, and its outcome.
/// </summary>
public sealed class TransferResultRow
{
    public TransferResultRow(
        long sourceElementId,
        string sourceName,
        long targetElementId,
        string targetName,
        string parameterName,
        TransferStatus status,
        string? reason = null)
    {
        SourceElementId = sourceElementId;
        SourceName = sourceName ?? throw new ArgumentNullException(nameof(sourceName));
        TargetElementId = targetElementId;
        TargetName = targetName ?? throw new ArgumentNullException(nameof(targetName));
        ParameterName = parameterName ?? throw new ArgumentNullException(nameof(parameterName));
        Status = status;
        Reason = reason;
    }

    public long SourceElementId { get; }

    public string SourceName { get; }

    public long TargetElementId { get; }

    public string TargetName { get; }

    public string ParameterName { get; }

    public TransferStatus Status { get; }

    /// <summary>The reason the transfer was skipped or failed; <see langword="null" /> on success.</summary>
    public string? Reason { get; }
}
