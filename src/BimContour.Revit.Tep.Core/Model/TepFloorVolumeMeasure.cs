using System;
using System.Collections.Generic;

namespace BimContour.Revit.Tep.Core.Model;

/// <summary>
///     Объём одного этажа, посчитанный по плите КР: площадь плиты перекрытия КР этажа × высота этажа
///     (расстояние между уровнем этажа и следующим уровнем). Заполняется Revit-слоем: по контуру плиты
///     строится проверочный элемент-объём, а значение позиции — сумма таких объёмов по этажам части.
/// </summary>
public sealed class TepFloorVolumeMeasure
{
    /// <summary>Создаёт измерение объёма этажа.</summary>
    /// <param name="documentKey">Ключ документа, из которого взята плита.</param>
    /// <param name="elementIds">
    ///     Id плит КР в их документе; у объединённой плиты этажа — все плиты, по контурам которых
    ///     построены проверочные объёмы.
    /// </param>
    /// <param name="floorNumber">Номер этажа.</param>
    /// <param name="levelName">Имя уровня этажа.</param>
    /// <param name="areaSquareMeters">Площадь плиты КР этажа, м².</param>
    /// <param name="heightMeters">Высота этажа (расстояние до следующего уровня), м.</param>
    /// <param name="volumeCubicMeters">Объём этажа = площадь × высота, м³.</param>
    /// <param name="createdElementIds">Id проверочных элементов-объёмов, построенных плагином.</param>
    /// <param name="source">Источник контура: «плита КР» (живая геометрия) или «контур плиты из связи».</param>
    /// <param name="note">Примечание (например, почему объём приблизительный).</param>
    /// <param name="corpus">Корпус плиты; может быть <see langword="null" />.</param>
    /// <param name="outerContourAreaSquareMeters">
    ///     Площадь плиты по внешнему контуру, м² — без отверстий и внутренних вырезов; объём этажа
    ///     считается по ней. <see langword="null" /> — совпадает с площадью плиты.
    /// </param>
    public TepFloorVolumeMeasure(
        string documentKey,
        IReadOnlyList<long> elementIds,
        int floorNumber,
        string? levelName,
        double areaSquareMeters,
        double heightMeters,
        double volumeCubicMeters,
        IReadOnlyList<long> createdElementIds,
        string source,
        string? note = null,
        string? corpus = null,
        double? outerContourAreaSquareMeters = null)
    {
        DocumentKey = documentKey;
        ElementIds = elementIds ?? Array.Empty<long>();
        FloorNumber = floorNumber;
        LevelName = levelName;
        AreaSquareMeters = areaSquareMeters;
        HeightMeters = heightMeters;
        VolumeCubicMeters = volumeCubicMeters;
        CreatedElementIds = createdElementIds ?? Array.Empty<long>();
        Source = source;
        Note = note;
        Corpus = corpus;
        OuterContourAreaSquareMeters = outerContourAreaSquareMeters ?? areaSquareMeters;
    }

    /// <summary>Ключ документа, из которого взята плита.</summary>
    public string DocumentKey { get; }

    /// <summary>
    ///     Id плит КР в их документе; у объединённой плиты этажа — все плиты, по контурам которых
    ///     построены проверочные объёмы.
    /// </summary>
    public IReadOnlyList<long> ElementIds { get; }

    /// <summary>Номер этажа.</summary>
    public int FloorNumber { get; }

    /// <summary>Имя уровня этажа.</summary>
    public string? LevelName { get; }

    /// <summary>Площадь плиты КР этажа, м².</summary>
    public double AreaSquareMeters { get; }

    /// <summary>Высота этажа (расстояние до следующего уровня), м.</summary>
    public double HeightMeters { get; }

    /// <summary>Объём этажа = площадь по внешнему контуру × высота, м³.</summary>
    public double VolumeCubicMeters { get; }

    /// <summary>
    ///     Площадь плиты по внешнему контуру, м²: отверстия и внутренние вырезы плиты не вычитаются —
    ///     по этой площади считается и моделируется строительный объём этажа.
    /// </summary>
    public double OuterContourAreaSquareMeters { get; }

    /// <summary>Id проверочных элементов-объёмов, построенных плагином.</summary>
    public IReadOnlyList<long> CreatedElementIds { get; }

    /// <summary>Источник контура: «плита КР» (живая геометрия) или «контур плиты из связи».</summary>
    public string Source { get; }

    /// <summary>Примечание (например, почему объём приблизительный).</summary>
    public string? Note { get; }

    /// <summary>Корпус плиты; может быть <see langword="null" />.</summary>
    public string? Corpus { get; }
}
