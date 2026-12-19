using System;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     «Примечание» проверочного элемента: в параметр <c>Demo_Примечание</c> пишется расчётная величина,
///     ради которой элемент построен, — длина стены периметра, площадь проверочного перекрытия, объём
///     проверочного объёма этажа. Так проверяющий видит значение прямо в свойствах элемента, не открывая
///     окно плагина и не измеряя геометрию.
/// </summary>
/// <remarks>
///     Параметр необязателен: если его нет в проекте (или он только для чтения / не текстовый), элемент
///     строится как раньше — запись пропускается. Значение пишется с единицей измерения в том же формате,
///     что и в окне плагина («310,40 м», «4 143,63 м²», «42 151,83 м³»), чтобы параметр читался без
///     дополнительных пояснений. Запись выполняется только при отличии от текущего значения, чтобы
///     повторный расчёт не помечал документ изменённым без необходимости.
/// </remarks>
internal static class TepCheckElementNote
{
    /// <summary>Имя параметра, в который пишется расчётная величина проверочного элемента.</summary>
    public const string ParameterName = "Demo_Примечание";

    /// <summary>
    ///     Пишет расчётную величину с единицей измерения в «Demo_Примечание», если параметр есть и доступен
    ///     на запись, а текущее значение отличается.
    /// </summary>
    /// <param name="element">Проверочный элемент; <see langword="null" /> — писать некуда.</param>
    /// <param name="value">Расчётная величина в единицах ТЭП (м, м², м³).</param>
    /// <param name="unit">Единица измерения величины.</param>
    public static void Apply(Element? element, double value, TepUnit unit)
    {
        if (element is null) return;

        try
        {
            Parameter? parameter = FindWritable(element);
            if (parameter is null) return;

            string text = Format(value, unit);
            if (string.Equals(parameter.AsString(), text, StringComparison.Ordinal)) return;

            parameter.Set(text);
        }
        catch (Exception)
        {
            // Примечание необязательно: без него проверочный элемент строится как раньше.
        }
    }

    /// <summary>
    ///     Нужно ли обновить «Demo_Примечание» проверочного элемента: параметр есть, доступен на запись
    ///     и его текущее значение отличается от расчётной величины. Позволяет открыть транзакцию только
    ///     тогда, когда запись действительно нужна.
    /// </summary>
    /// <param name="element">Проверочный элемент.</param>
    /// <param name="value">Расчётная величина в единицах ТЭП (м, м², м³).</param>
    /// <param name="unit">Единица измерения величины.</param>
    public static bool NeedsUpdate(Element? element, double value, TepUnit unit)
    {
        if (element is null) return false;

        try
        {
            Parameter? parameter = FindWritable(element);
            return parameter is not null
                   && !string.Equals(parameter.AsString(), Format(value, unit), StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    ///     Значение с единицей измерения для «Demo_Примечание», в формате окна плагина.
    /// </summary>
    public static string Format(double value, TepUnit unit) =>
        TepValueText.Number(value) + " " + TepUnitText.Short(unit);

    /// <summary>Текстовый параметр «Demo_Примечание», доступный на запись, или <see langword="null" />.</summary>
    private static Parameter? FindWritable(Element element)
    {
        Parameter? parameter = element.LookupParameter(ParameterName);
        if (parameter is null || parameter.IsReadOnly) return null;
        return parameter.StorageType == StorageType.String ? parameter : null;
    }
}
