using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     Russian labels of the fill statuses, shared by the results table and its filter.
/// </summary>
internal static class ElementStatusLabel
{
    public static string For(ElementStatus status) => status switch
    {
        ElementStatus.Applied => "Записано",
        ElementStatus.Converted => "Преобразовано",
        ElementStatus.Unchanged => "Без изменений",
        ElementStatus.MissingParameter => "Нет параметра",
        ElementStatus.ReadOnly => "Только чтение",
        ElementStatus.Failed => "Ошибка записи",
        ElementStatus.UndeterminedLevel => "Не определён уровень",
        _ => status.ToString()
    };
}
