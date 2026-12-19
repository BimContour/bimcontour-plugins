using System;
using System.Globalization;

namespace BimContour.Revit.Tep.Core.Model;

/// <summary>
///     Формат «Марки» проверочной стены периметра:
///     <c>&lt;префикс&gt;&lt;ключ плиты&gt;#&lt;номер участка&gt;</c>. Номер участка делает «Марку»
///     уникальной в документе: все участки стены одной плиты раньше получали одинаковую «Марку», Revit
///     выдавал предупреждение о повторяющихся значениях и откатывал транзакцию построения проверочных
///     стен — в модели не оставалось стен, а кнопка «Показать контур в модели» сообщала «Стены периметра
///     не найдены». Разбор понимает и «Марки» прошлых версий без номера участка, поэтому ранее
///     построенные стены переиспользуются, а не считаются чужими.
/// </summary>
public static class TepPerimeterWallMark
{
    /// <summary>Разделитель ключа плиты и номера участка в «Марке».</summary>
    public const char SegmentSeparator = '#';

    /// <summary>«Марка» участка стены, уникальная в пределах документа.</summary>
    /// <param name="prefix">Префикс «Марки» части здания (НЧ или ПЧ).</param>
    /// <param name="plateKey">Ключ плиты этажа: «этаж:id» или «этаж:id1+id2+…» для объединённой плиты.</param>
    /// <param name="segment">Номер участка стены, начиная с 1.</param>
    public static string Format(string prefix, string plateKey, int segment)
    {
        if (string.IsNullOrEmpty(prefix)) throw new ArgumentException("Префикс «Марки» не задан.", nameof(prefix));
        if (string.IsNullOrEmpty(plateKey)) throw new ArgumentException("Ключ плиты не задан.", nameof(plateKey));
        if (segment <= 0) throw new ArgumentOutOfRangeException(nameof(segment), segment, "Номер участка начинается с 1.");

        return prefix + plateKey + SegmentSeparator + segment.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Ключ плиты из «Марки» стены (без номера участка). <see langword="false" /> — марки нет, она
    ///     пустая или принадлежит другой части здания (другой префикс).
    /// </summary>
    /// <param name="mark">«Марка» стены.</param>
    /// <param name="prefix">Префикс «Марки» части здания (НЧ или ПЧ).</param>
    /// <param name="plateKey">Ключ плиты; <see langword="null" />, если разобрать не удалось.</param>
    public static bool TryParse(string? mark, string prefix, out string? plateKey)
    {
        plateKey = null;
        if (string.IsNullOrWhiteSpace(mark) || string.IsNullOrEmpty(prefix)) return false;
        if (!mark!.StartsWith(prefix, StringComparison.Ordinal)) return false;

        string value = mark.Substring(prefix.Length).Trim();
        int segmentSeparator = value.IndexOf(SegmentSeparator);
        if (segmentSeparator >= 0) value = value.Substring(0, segmentSeparator).Trim();
        if (value.Length == 0) return false;

        plateKey = value;
        return true;
    }
}
