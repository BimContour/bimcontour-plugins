using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Tep.Core.Calculation;

/// <summary>
///     Один шаг проверки расчёта позиции — таблица с заголовками и строками, которую можно показать
///     проверяющему: откуда взято значение, какие этажи/документы/элементы участвовали.
/// </summary>
public sealed class TepTraceSection
{
    private static readonly string[] Empty = new string[0];

    /// <summary>
    ///     Создаёт шаг проверки.
    /// </summary>
    /// <param name="title">Заголовок шага, например «Этажи надземной части».</param>
    /// <param name="headers">Заголовки колонок таблицы шага.</param>
    /// <param name="rows">Строки таблицы шага (каждая — массив значений колонок).</param>
    /// <param name="note">Пояснение под таблицей (формула, причина).</param>
    public TepTraceSection(string title, IReadOnlyList<string>? headers = null, IReadOnlyList<string[]>? rows = null, string? note = null)
    {
        Title = title;
        Headers = headers ?? Empty;
        Rows = rows ?? new List<string[]>();
        Note = note;
    }

    /// <summary>Заголовок шага.</summary>
    public string Title { get; }

    /// <summary>Заголовки колонок.</summary>
    public IReadOnlyList<string> Headers { get; }

    /// <summary>Строки таблицы.</summary>
    public IReadOnlyList<string[]> Rows { get; }

    /// <summary>Пояснение под таблицей.</summary>
    public string? Note { get; }

    /// <summary>Есть ли в шаге данные для отображения.</summary>
    public bool HasRows => Rows.Count > 0;
}

/// <summary>
///     Проверочный след расчёта позиции: набор шагов, показывающих процесс получения значения.
/// </summary>
public sealed class TepTrace
{
    private static readonly TepTrace EmptyTrace = new(new List<TepTraceSection>());

    /// <summary>
    ///     Создаёт след расчёта.
    /// </summary>
    /// <param name="sections">Шаги расчёта в порядке выполнения.</param>
    public TepTrace(IReadOnlyList<TepTraceSection> sections)
    {
        Sections = sections;
    }

    /// <summary>Шаги расчёта.</summary>
    public IReadOnlyList<TepTraceSection> Sections { get; }

    /// <summary>Пустой след (метод ничего не проверял).</summary>
    public static TepTrace Empty => EmptyTrace;

    /// <summary>Есть ли что показать проверяющему.</summary>
    public bool IsEmpty => Sections.Count == 0;

    /// <summary>Количество шагов.</summary>
    public int Count => Sections.Count;

    /// <summary>
    ///     Создаёт след из одного шага.
    /// </summary>
    public static TepTrace Single(string title, IReadOnlyList<string>? headers = null, IReadOnlyList<string[]>? rows = null, string? note = null) =>
        new(new[] { new TepTraceSection(title, headers, rows, note) });

    /// <summary>
    ///     Создаёт след из набора шагов.
    /// </summary>
    public static TepTrace FromSections(params TepTraceSection[] sections) => new(sections ?? new TepTraceSection[0]);

    /// <summary>
    ///     Собирает шаги в один след.
    /// </summary>
    public static TepTrace Union(IEnumerable<TepTraceSection> sections) => new(sections.ToList());
}
