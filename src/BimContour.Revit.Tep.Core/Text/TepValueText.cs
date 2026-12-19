using System;
using System.Globalization;
using BimContour.Revit.Tep.Core.Calculation;

namespace BimContour.Revit.Tep.Core.Text;

/// <summary>
///     Форматирование значений и чисел для окна плагина, проверочных таблиц и буфера обмена.
/// </summary>
public static class TepValueText
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    /// <summary>Форматирует значение в единицах позиции: «2 944,12» для метров, «144» для штук.</summary>
    public static string Format(double? value, TepUnit unit)
    {
        if (value is null) return "—";
        return unit == TepUnit.Piece
            ? value.Value.ToString("N0", Russian)
            : value.Value.ToString("N2", Russian);
    }

    /// <summary>Форматирует число с двумя знаками: «5,25».</summary>
    public static string Number(double value) => value.ToString("N2", Russian);

    /// <summary>Форматирует целое число: «144».</summary>
    public static string Integer(int value) => value.ToString("N0", Russian);

    /// <summary>Форматирует отметку уровня: «−9,90 м».</summary>
    public static string Elevation(double value) => Number(value) + " м";
}
