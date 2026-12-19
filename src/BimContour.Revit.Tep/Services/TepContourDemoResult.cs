using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Результат создания проверочных элементов (площадей по контурам, стен, объёмов): какие элементы
///     созданы, что сообщили сервисы и сколько проверочных элементов осталось в модели. Сообщения больше
///     не выводятся в строку состояния целиком — окно показывает их во вкладке «Результаты».
/// </summary>
public sealed class TepContourDemoResult
{
    /// <summary>Создаёт результат.</summary>
    /// <param name="createdElementIds">Id созданных/выделенных проверочных элементов.</param>
    /// <param name="messages">Сообщения сервисов: что создано/переиспользовано и почему что-то пропущено.</param>
    /// <param name="error">Ошибка, если операцию выполнить не удалось.</param>
    /// <param name="modelCounts">
    ///     Подсчёт проверочных элементов, оставшихся в модели; <see langword="null" /> — не выполнялся
    ///     (например, операция завершилась ошибкой).
    /// </param>
    public TepContourDemoResult(
        IReadOnlyList<long>? createdElementIds = null,
        IReadOnlyList<string>? messages = null,
        string? error = null,
        TepCheckElementsReport? modelCounts = null)
    {
        CreatedElementIds = createdElementIds ?? Array.Empty<long>();
        Messages = messages ?? Array.Empty<string>();
        Error = error;
        ModelCounts = modelCounts;
    }

    /// <summary>Создаёт результат с пояснениями и ошибкой без созданных элементов.</summary>
    /// <param name="messages">Пояснения: какие этажи пропущены и почему, что заменено/удалено.</param>
    /// <param name="error">Ошибка, если создать не удалось ничего.</param>
    public TepContourDemoResult(IReadOnlyList<string> messages, string? error)
        : this(null, messages, error)
    {
    }

    /// <summary>Id созданных проверочных элементов (остаются в модели для сверки площади/периметра).</summary>
    public IReadOnlyList<long> CreatedElementIds { get; }

    /// <summary>Пояснения: какие этажи пропущены и почему, что заменено/удалено.</summary>
    public IReadOnlyList<string> Messages { get; }

    /// <summary>Ошибка, если создать не удалось ничего.</summary>
    public string? Error { get; }

    /// <summary>
    ///     Сколько проверочных элементов осталось в активном документе после операции, по кодам позиций;
    ///     <see langword="null" /> — подсчёт не выполнялся. Вкладка «Результаты» показывает его в сводке
    ///     и в таблице по позициям.
    /// </summary>
    public TepCheckElementsReport? ModelCounts { get; }

    /// <summary>Сколько перекрытий создано.</summary>
    public int CreatedCount => CreatedElementIds.Count;

    /// <summary>Есть ошибка.</summary>
    public bool HasError => !string.IsNullOrEmpty(Error);

    /// <summary>Возвращает копию результата с подсчётом проверочных элементов в модели.</summary>
    /// <param name="modelCounts">Подсчёт элементов после операции.</param>
    public TepContourDemoResult WithModelCounts(TepCheckElementsReport? modelCounts) =>
        new(CreatedElementIds, Messages, Error, modelCounts);
}

/// <summary>
///     Общие пометки проверочных элементов ТЭП: по ним плагин находит и удаляет созданные элементы.
/// </summary>
public static class TepContourDemo
{
    /// <summary>Значение параметра «Комментарии» у созданных проверочных перекрытий (прежняя версия).</summary>
    public const string CommentsMarker = "ТЭП: проверочный контур ГНС (можно удалить)";

    /// <summary>
    ///     Значение параметра «Комментарии» у проверочной площади — обобщённой модели, построенной по
    ///     контуру. Перекрытия Revit при показе контура удаляет (конфликт пересечения), поэтому проверочная
    ///     геометрия площадей строится как обобщённая модель: её Revit не трогает, и её можно выделить.
    /// </summary>
    public const string PlateCommentsMarker = "ТЭП: проверочная площадь (можно удалить)";

    /// <summary>
    ///     «Марка» проверочной площади: код позиции, корпус (если он известен) и id элемента, например
    ///     «ТЭП 777.13 · 123456». Код в марке показывает принадлежность позиции, а id делает марку
    ///     уникальной — на повторяющиеся значения Revit предупреждает и откатывает транзакцию.
    /// </summary>
    /// <param name="code">Код проверочного элемента позиции.</param>
    /// <param name="corpus">Корпус расчёта; <see langword="null" /> или «Без корпуса» — в марку не пишется.</param>
    /// <param name="elementId">Id созданного элемента.</param>
    public static string BuildMark(TepCheckElementCode code, string? corpus, ElementId elementId)
    {
        if (code is null) throw new ArgumentNullException(nameof(code));

        string corpusSuffix = TepCorpus.IsUnknown(corpus) ? string.Empty : ": " + TepCorpus.Resolve(corpus);
        return code.TypeName + corpusSuffix + " · " + elementId.ToLong();
    }
}
