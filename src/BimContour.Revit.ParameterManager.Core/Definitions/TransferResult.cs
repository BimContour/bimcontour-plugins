using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     The result of an applied transfer: every computed row plus summary counts.
/// </summary>
public sealed class TransferResult
{
    public TransferResult(IReadOnlyList<TransferResultRow> rows)
    {
        Rows = rows ?? throw new ArgumentNullException(nameof(rows));
    }

    public IReadOnlyList<TransferResultRow> Rows { get; }

    public int AppliedCount => Rows.Count(row => row.Status == TransferStatus.Applied);

    public int ConvertedCount => Rows.Count(row => row.Status == TransferStatus.Converted);

    public int NoChangeCount => Rows.Count(row => row.Status == TransferStatus.NoChange);

    public int SkippedCount => Rows.Count(row => row.Status is TransferStatus.SourceMissing
        or TransferStatus.TargetMissing
        or TransferStatus.TypeMismatch
        or TransferStatus.ReadOnly);

    public int FailedCount => Rows.Count(row => row.Status == TransferStatus.Failed);
}
