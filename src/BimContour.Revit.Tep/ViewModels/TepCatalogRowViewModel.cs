using System.Globalization;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Строка вкладки «Позиции»: позиция каталога ТЭП и её методы расчёта с выбранным методом. Строка
///     строится по каталогу и реестру методов Core, поэтому справочная страница заполнена без расчёта;
///     значения позиций показываются на вкладке «Расчёт».
/// </summary>
public sealed partial class TepCatalogRowViewModel : ObservableObject
{
    private const string NotImplementedName = "не реализован";
    private const string NotImplementedDescription =
        "Позиция заявлена в каталоге, но метод её расчёта ещё не реализован в текущей сборке.";

    /// <summary>
    ///     Создаёт строку позиции каталога.
    /// </summary>
    /// <param name="position">Позиция каталога.</param>
    /// <param name="methods">Методы позиции в порядке каталога (первый — метод по умолчанию).</param>
    /// <param name="selectedMethod">
    ///     Выбранный метод (сохранённый в настройках); <see langword="null" /> или метод не из списка —
    ///     берётся первый метод <paramref name="methods" />.
    /// </param>
    public TepCatalogRowViewModel(
        TepPosition position,
        IReadOnlyList<ITepPositionMethod> methods,
        ITepPositionMethod? selectedMethod)
    {
        if (position is null) throw new ArgumentNullException(nameof(position));

        Position = position;
        Methods = methods ?? Array.Empty<ITepPositionMethod>();
        _selectedMethod = FindMethod(Methods, selectedMethod) ?? (Methods.Count > 0 ? Methods[0] : null);

        Number = position.Order.ToString(CultureInfo.InvariantCulture);
        NumberValue = position.Order;
        Title = position.Title;
        Group = position.Group;
        UnitText = TepUnitText.Short(position.Unit);
        Hint = position.Hint;
    }

    /// <summary>Выбор метода у позиции изменился: вкладка сохраняет выбор и пересчитывает отчёт.</summary>
    public event Action<TepCatalogRowViewModel>? MethodSelectionChanged;

    /// <summary>Позиция каталога, к которой относится строка.</summary>
    public TepPosition Position { get; }

    /// <summary>Номер позиции в каталоге текстом: колонка «№».</summary>
    public string Number { get; }

    /// <summary>Номер позиции числом: путь сортировки колонки «№».</summary>
    public int NumberValue { get; }

    /// <summary>Наименование позиции.</summary>
    public string Title { get; }

    /// <summary>Группа позиции: площади, периметры, этажи, высоты, поверхности и объёмы, машиноместа.</summary>
    public string Group { get; }

    /// <summary>Короткая подпись единицы измерения: «м²», «м³», «м», «шт».</summary>
    public string UnitText { get; }

    /// <summary>Методы расчёта позиции в порядке каталога (первый — по умолчанию).</summary>
    public IReadOnlyList<ITepPositionMethod> Methods { get; }

    /// <summary>Выбранный метод расчёта позиции; <see langword="null" /> — методов в сборке нет.</summary>
    [ObservableProperty] private ITepPositionMethod? _selectedMethod;

    /// <summary>У позиции есть выбор метода: в колонке «Метод» показывается раскрывающийся список.</summary>
    public bool HasMethodChoice => Methods.Count > 1;

    /// <summary>Название выбранного метода расчёта или «не реализован».</summary>
    public string MethodDisplayName => SelectedMethod?.DisplayName ?? NotImplementedName;

    /// <summary>Описание правила выбранного метода расчёта.</summary>
    public string MethodDescription => SelectedMethod?.Description ?? NotImplementedDescription;

    /// <summary>Короткое пояснение методики позиции из каталога.</summary>
    public string Hint { get; }

    /// <summary>Наименование с пояснением методики: тултип ячейки «Наименование».</summary>
    public string TitleHint => Hint.Length == 0 ? Title : Title + Environment.NewLine + Hint;

    /// <summary>
    ///     Описание сменившегося метода: название и правило зависят от <see cref="SelectedMethod" />,
    ///     поэтому оба свойства обновляются вместе с выбором.
    /// </summary>
    partial void OnSelectedMethodChanged(ITepPositionMethod? value)
    {
        OnPropertyChanged(nameof(MethodDisplayName));
        OnPropertyChanged(nameof(MethodDescription));
        MethodSelectionChanged?.Invoke(this);
    }

    /// <summary>Метод из списка по выбранному методу (сравнение по id) или <see langword="null" />.</summary>
    private static ITepPositionMethod? FindMethod(
        IReadOnlyList<ITepPositionMethod> methods,
        ITepPositionMethod? selectedMethod)
    {
        if (selectedMethod is null) return null;

        foreach (ITepPositionMethod method in methods)
        {
            if (string.Equals(method.Id, selectedMethod.Id, StringComparison.Ordinal)) return method;
        }

        return null;
    }
}
