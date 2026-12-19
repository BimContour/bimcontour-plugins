namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Статус расчёта позиции или отдельного шага.
/// </summary>
public enum TepResultStatus
{
    /// <summary>Значение получено.</summary>
    Calculated = 0,

    /// <summary>Данных для расчёта в модели недостаточно (нет параметра, нет уровней, нет связей и т. п.).</summary>
    NoData = 1,

    /// <summary>Метод расчёта ещё не реализован (позиция только заявлена в каталоге).</summary>
    NotImplemented = 2,

    /// <summary>Во время расчёта произошла ошибка; текст — в примечании.</summary>
    Error = 3,

    /// <summary>Значение получено с предупреждением (например, часть этажей не найдена).</summary>
    Warning = 4
}

/// <summary>
///     Текстовые подписи статусов расчёта.
/// </summary>
public static class TepResultStatusText
{
    /// <summary>Подпись статуса для таблицы результатов.</summary>
    public static string Get(TepResultStatus status)
    {
        switch (status)
        {
            case TepResultStatus.Calculated: return "Посчитано";
            case TepResultStatus.NoData: return "Нет данных";
            case TepResultStatus.NotImplemented: return "Не реализовано";
            case TepResultStatus.Error: return "Ошибка";
            default: return "Предупреждение";
        }
    }
}
