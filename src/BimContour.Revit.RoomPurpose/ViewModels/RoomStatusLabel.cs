using BimContour.Revit.RoomPurpose.Core.Definitions;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     Russian labels of the fill statuses, shared by the results table and its filter.
/// </summary>
internal static class RoomStatusLabel
{
    public static string For(ElementStatus status) => status switch
    {
        ElementStatus.Applied => "Записано",
        ElementStatus.Unchanged => "Без изменений",
        ElementStatus.MissingParameter => "Нет параметра",
        ElementStatus.ReadOnly => "Только чтение",
        ElementStatus.Failed => "Ошибка записи",
        _ => status.ToString()
    };
}
