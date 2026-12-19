using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.ViewModels;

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
        _ => status.ToString()
    };
}
