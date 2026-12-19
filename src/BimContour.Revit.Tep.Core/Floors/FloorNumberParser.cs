using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BimContour.Revit.Tep.Core.Floors;

/// <summary>
///     Разбор номера этажа из значения параметра этажа и из имени уровня Revit.
/// </summary>
public static class FloorNumberParser
{
    private static readonly Regex ParameterNumber = new(@"^\s*(?<num>[-+]?\d+)\s*(этаж)?\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Число после «этаж» — номер этажа, но не отметка: у имён вида «Этаж_13_+48.900» число «+48»
    // — начало отметки «+48.900», а не этаж 48. Дробная часть после числа означает, что это отметка,
    // поэтому такие имена номер этажа не несут.
    private static readonly Regex LevelFloorNumber = new(
        @"этаж[\s_]*(?<num>[-+]?\d+)(?![\d\.,])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Имена уровней проекта МОЛД: «13 Этаж_+48.900» — номер этажа стоит до слова «этаж».
    // У имени «01.1_Этаж_1.800_Марш лестницы» до «этаж» стоит «01.1» — это не целый номер, не матчится.
    private static readonly Regex LeadingLevelNumber = new(
        @"^\s*(?<num>[-+]?\d+)\s*[_\s-]+этаж",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    ///     Разбирает значение параметра этажа: «1», «-2», «-02», « 3 этаж ». Возвращает <see langword="null" />,
    ///     если значение пустое или не является целым числом.
    /// </summary>
    public static int? ParseParameterValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        Match match = ParameterNumber.Match(value);
        if (!match.Success) return null;
        return int.TryParse(match.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
            ? number
            : null;
    }

    /// <summary>
    ///     Пытается определить номер этажа из имени уровня: «Этаж_01_0.000» → 1, «Этаж _-02» → -2,
    ///     «Этаж 3» → 3, «13 Этаж_+48.900» → 13. Отметка в имени («+48.900», «1.800») номером
    ///     этажа не считается. Возвращает <see langword="null" />, если имени нет номера этажа.
    /// </summary>
    public static int? ParseLevelName(string? levelName)
    {
        if (string.IsNullOrWhiteSpace(levelName)) return null;

        // «Этаж_NN» / «Этаж NN»: число после слова «этаж», но не начало отметки с дробной частью.
        Match match = LevelFloorNumber.Match(levelName);
        if (match.Success) return ParseNumber(match);

        // «NN Этаж_+X.XXX»: номер этажа стоит до слова «этаж».
        match = LeadingLevelNumber.Match(levelName);
        return match.Success ? ParseNumber(match) : null;
    }

    private static int? ParseNumber(Match match) =>
        int.TryParse(match.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
            ? number
            : null;

    /// <summary>
    ///     Строковое представление номера этажа для таблиц: «1», «-2».
    /// </summary>
    public static string Format(int floorNumber) => floorNumber.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    ///     Строковое представление номера этажа для таблиц с подписью: «1 этаж».
    /// </summary>
    public static string FormatWithSuffix(int floorNumber) => floorNumber + " этаж";
}
