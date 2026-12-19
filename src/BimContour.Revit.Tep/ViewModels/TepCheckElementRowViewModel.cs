namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Строка таблицы «Элементы проверки» вкладки «Результаты»: сколько проверочных элементов одной
///     позиции одного кода лежит в активном документе.
/// </summary>
public sealed class TepCheckElementRowViewModel
{
    /// <summary>Создаёт строку таблицы подсчёта.</summary>
    /// <param name="code">Код проверочного элемента «777.NN»; «—» — элемент без кода (наследие).</param>
    /// <param name="position">Наименование позиции каталога ТЭП или пояснение для элементов без кода.</param>
    /// <param name="category">Категория Revit проверочных элементов.</param>
    /// <param name="count">Сколько таких элементов в документе.</param>
    public TepCheckElementRowViewModel(string code, string position, string category, int count)
    {
        Code = code;
        Position = position;
        Category = category;
        Count = count;
    }

    /// <summary>Код проверочного элемента «777.NN»; «—» — проверочный элемент без кода.</summary>
    public string Code { get; }

    /// <summary>Наименование позиции каталога ТЭП.</summary>
    public string Position { get; }

    /// <summary>Категория Revit проверочных элементов.</summary>
    public string Category { get; }

    /// <summary>Количество элементов.</summary>
    public int Count { get; }
}
