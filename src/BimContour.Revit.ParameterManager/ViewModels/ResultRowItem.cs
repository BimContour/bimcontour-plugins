using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A display wrapper over a transfer result row, adding a localized status label for the results grid.
/// </summary>
public sealed class ResultRowItem
{
    public ResultRowItem(TransferResultRow row)
    {
        SourceElementId = row.SourceElementId;
        SourceName = row.SourceName;
        TargetElementId = row.TargetElementId;
        TargetName = row.TargetName;
        ParameterName = row.ParameterName;
        StatusText = StatusLabel(row.Status);
        Reason = row.Reason ?? string.Empty;
    }

    public long SourceElementId { get; }

    public string SourceName { get; }

    public long TargetElementId { get; }

    public string TargetName { get; }

    public string ParameterName { get; }

    public string StatusText { get; }

    /// <summary>The reason the row was skipped or failed, shown as the status tooltip.</summary>
    public string Reason { get; }

    private static string StatusLabel(TransferStatus status) => status switch
    {
        TransferStatus.Applied => "Применён",
        TransferStatus.Converted => "Преобразовано",
        TransferStatus.NoChange => "Без изменений",
        TransferStatus.SourceMissing => "Нет параметра-источника",
        TransferStatus.TargetMissing => "Нет параметра-приёмника",
        TransferStatus.TypeMismatch => "Несовместимые типы",
        TransferStatus.ReadOnly => "Только чтение",
        TransferStatus.Failed => "Ошибка",
        _ => status.ToString()
    };
}
