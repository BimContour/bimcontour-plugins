using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.MullionMerge.Core.Results;

/// <summary>Outcome of one processed curtain wall.</summary>
public enum MergeStatus
{
    Applied,
    Skipped,
    Error
}

/// <summary>Plain report row for one curtain wall of the selected type.</summary>
public sealed record MergeReportRow(
    long WallId,
    string WallTypeName,
    MergeStatus Status,
    string Message,
    IReadOnlyList<long> PreservedPanelIds);

/// <summary>All rows of one batch plus the selected curtain-wall type name.</summary>
public sealed record MergeRunResult(
    string CurtainWallTypeName,
    IReadOnlyList<MergeReportRow> Rows)
{
    public int AppliedCount => Rows.Count(row => row.Status == MergeStatus.Applied);
    public int SkippedCount => Rows.Count(row => row.Status == MergeStatus.Skipped);
    public int ErrorCount => Rows.Count(row => row.Status == MergeStatus.Error);
}

/// <summary>User-facing Russian labels and summary lines of the result table.</summary>
public static class MergeText
{
    public static string StatusLabel(MergeStatus status) => status switch
    {
        MergeStatus.Applied => "Изменён",
        MergeStatus.Skipped => "Пропущен",
        MergeStatus.Error => "Ошибка",
        _ => "Неизвестно"
    };

    public static string RunSummary(MergeRunResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));
        return "Тип «" + result.CurtainWallTypeName + "»: изменено " + result.AppliedCount
            + ", пропущено " + result.SkippedCount
            + ", ошибок " + result.ErrorCount + ".";
    }
}
