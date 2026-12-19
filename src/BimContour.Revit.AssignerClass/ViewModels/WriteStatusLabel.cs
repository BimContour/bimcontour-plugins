using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Russian labels of the write statuses, shared by the preview table and its filters.
/// </summary>
internal static class WriteStatusLabel
{
    public static string For(WriteStatus status, bool applied = false) => status switch
    {
        WriteStatus.WrittenToType => "Записано в тип",
        WriteStatus.DuplicatedType => applied ? "Создан новый тип" : "Будет создан новый тип",
        WriteStatus.Unchanged => "Без изменений",
        WriteStatus.NoAssignment => "Нет назначения",
        WriteStatus.Failed => "Ошибка записи",
        _ => status.ToString()
    };
}
