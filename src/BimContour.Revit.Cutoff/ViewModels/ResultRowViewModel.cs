using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>Вид строки результата: задаёт цвет статуса в таблице.</summary>
public enum ResultRowKind
{
    /// <summary>Нейтральная информация.</summary>
    Info,

    /// <summary>Операция успешно выполнена.</summary>
    Success,

    /// <summary>Элемент пропущен по уважительной причине.</summary>
    Skipped,

    /// <summary>Предупреждение.</summary>
    Warning,

    /// <summary>Ошибка.</summary>
    Error
}

/// <summary>
///     Одна строка общей таблицы результатов: какая операция, какой элемент/этаж, статус и
///     пояснение. Таблица общая для всех операций плагина, поэтому строка не зависит от
///     конкретного типа результата.
/// </summary>
public sealed class ResultRowViewModel
{
    private static readonly Brush ErrorBrush = new SolidColorBrush(MediaColor.FromRgb(0xC4, 0x2B, 0x1C));
    private static readonly Brush WarningBrush = new SolidColorBrush(MediaColor.FromRgb(0xC7, 0x7C, 0x0B));
    private static readonly Brush SuccessBrush = new SolidColorBrush(MediaColor.FromRgb(0x10, 0x7C, 0x10));
    private static readonly Brush SkippedBrush = new SolidColorBrush(MediaColor.FromRgb(0x8A, 0x8A, 0x8A));
    private static readonly Brush InfoBrush = new SolidColorBrush(MediaColor.FromRgb(0x33, 0x33, 0x33));

    /// <summary>Создаёт строку результата.</summary>
    public ResultRowViewModel(
        string operation,
        string level,
        ResultRowKind kind,
        string status,
        long elementId = 0,
        int count = 0,
        double lengthMm = 0,
        string message = "",
        IReadOnlyList<long>? elementIds = null)
    {
        Operation = operation;
        Level = level;
        Kind = kind;
        Status = status;
        ElementId = elementId;
        Count = count;
        LengthMm = lengthMm;
        Message = message;

        // Строка «этаж» операции построения соответствует сразу нескольким созданным элементам:
        // для таблицы показываем первый id, а выделять/копировать нужно все.
        var ids = new List<long>();
        if (elementId > 0) ids.Add(elementId);
        if (elementIds != null) ids.AddRange(elementIds.Where(id => id > 0));
        ElementIds = ids.Distinct().ToArray();
    }

    /// <summary>Имя операции, к которой относится строка.</summary>
    public string Operation { get; }

    /// <summary>Этаж/уровень строки (имя уровня или отметка низа этажа).</summary>
    public string Level { get; }

    /// <summary>Вид статуса.</summary>
    public ResultRowKind Kind { get; }

    /// <summary>Подпись статуса.</summary>
    public string Status { get; }

    /// <summary>Id элемента модели, если строка про элемент (0 — нет).</summary>
    public long ElementId { get; }

    /// <summary>
    ///     Все id элементов модели строки: для операции построения строка-этаж содержит id всех
    ///     созданных на нём экземпляров. Пусто, если строка не про элементы модели.
    /// </summary>
    public IReadOnlyList<long> ElementIds { get; }

    /// <summary>Количество элементов/отрезков строки.</summary>
    public int Count { get; }

    /// <summary>Длина, мм (0 — не применима).</summary>
    public double LengthMm { get; }

    /// <summary>Длина для таблицы; пустая строка, если длины нет.</summary>
    public string LengthText => LengthMm > 0 ? LengthMm.ToString("0.#") : string.Empty;

    /// <summary>Пояснение/причина статуса.</summary>
    public string Message { get; }

    /// <summary>Цвет подписи статуса.</summary>
    public Brush StatusBrush => Kind switch
    {
        ResultRowKind.Error => ErrorBrush,
        ResultRowKind.Warning => WarningBrush,
        ResultRowKind.Success => SuccessBrush,
        ResultRowKind.Skipped => SkippedBrush,
        _ => InfoBrush
    };
}
