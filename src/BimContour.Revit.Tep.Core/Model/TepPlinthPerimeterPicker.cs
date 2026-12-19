using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.Tep.Core.Model;

/// <summary>
///     Выбор измерения периметра, по которому считается периметр НЧ (позиция 6).
/// </summary>
/// <remarks>
///     <para>
///         Позиция 6 — «Периметры НЧ (по ГНС (фасад) в уровне цоколя)»: это линия наружных стен в уровне
///         цоколя, а не контур плиты 1-го этажа. В КР-модели наружных стен нет, но линия фасада совпадает
///         с наружным рядом несущих колонн, а он стоит на плите перекрытия <b>над цоколем</b> (плита 2-го
///         этажа). Поэтому по умолчанию периметр НЧ берётся по плите перекрытия над цоколем: вырезы плиты
///         1-го этажа (проезды, входные группы) на значение не влияют.
///     </para>
///     <para>
///         Если плиты над цоколем нет (например, одноэтажное здание), берётся плита самого цоколя — это
///         прежний расчёт по плите 1-го этажа. Отдельный метод «по плите 1-го этажа» остаётся в каталоге
///         позиции для моделей, где контур плиты цоколя и есть линия фасада.
///     </para>
/// </remarks>
public static class TepPlinthPerimeterPicker
{
    /// <summary>Номер этажа цоколя (1-го надземного этажа).</summary>
    public const int PlinthFloorNumber = 1;

    /// <summary>Номер этажа плиты перекрытия над цоколем — по ней стоит наружный ряд несущих колонн.</summary>
    public const int FloorAbovePlinthNumber = 2;

    /// <summary>
    ///     Измерение периметра по плите перекрытия над цоколем (2-го этажа); если такой плиты нет —
    ///     по плите самого цоколя (1-го этажа), а если нет и её — <see langword="null" />.
    /// </summary>
    public static TepPlinthPerimeterMeasure? SelectFloorAbovePlinth(
        IReadOnlyList<TepPlinthPerimeterMeasure>? measures)
    {
        if (measures is null || measures.Count == 0) return null;

        return measures.FirstOrDefault(measure => measure.FloorNumber == FloorAbovePlinthNumber)
               ?? measures.FirstOrDefault(measure => measure.FloorNumber == PlinthFloorNumber);
    }

    /// <summary>Измерение периметра по плите самого цоколя (1-го этажа) или <see langword="null" />.</summary>
    public static TepPlinthPerimeterMeasure? SelectPlinthSlab(IReadOnlyList<TepPlinthPerimeterMeasure>? measures)
    {
        if (measures is null || measures.Count == 0) return null;

        return measures.FirstOrDefault(measure => measure.FloorNumber == PlinthFloorNumber);
    }
}
