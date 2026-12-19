namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Один этап сбора снимка модели для окна прогресса: текст этапа и счётчики обработанных/всего
///     документов. Сообщения короткие («Чтение уровней…», «Чтение элементов: документ N/M…»,
///     «Готово»), чтобы окно прогресса не перерисовывалось на каждый элемент огромной модели.
/// </summary>
public sealed class TepProgress
{
    /// <summary>
    ///     Создаёт описание этапа сбора снимка.
    /// </summary>
    /// <param name="message">Текст этапа для окна прогресса.</param>
    /// <param name="current">Сколько документов уже обработано.</param>
    /// <param name="total">Сколько документов участвует в сборе.</param>
    public TepProgress(string message, int current, int total)
    {
        Message = message ?? string.Empty;
        Current = current;
        Total = total;
    }

    /// <summary>Текст этапа.</summary>
    public string Message { get; }

    /// <summary>Обработано документов.</summary>
    public int Current { get; }

    /// <summary>Всего документов в сборе.</summary>
    public int Total { get; }
}
