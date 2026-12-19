using System;
using System.Collections.Generic;

namespace BimContour.Revit.Tep.Core.Model;

/// <summary>
///     Измерение периметра НЧ по плите КР 1-го этажа: какие плиты выбраны, какие стены построены по их
///     внешнему контуру и какова их суммарная длина. Заполняется Revit-слоем (стены физически строятся
///     в активном документе) и передаётся в Core через снимок модели: позиция 6 берёт длину стены как
///     периметр НЧ, потому что Revit-стена по контуру точно повторяет периметр плиты (включая дуги).
/// </summary>
public sealed class TepPlinthPerimeterMeasure
{
    /// <summary>Создаёт измерение периметра по плите КР одного этажа.</summary>
    /// <param name="documentKey">Ключ документа, из которого взята плита.</param>
    /// <param name="elementIds">
    ///     Id плит КР в их документе; у объединённой плиты этажа — все плиты, по общему контуру которых
    ///     построена стена.
    /// </param>
    /// <param name="floorNumber">Номер этажа, на уровне которого построена стена.</param>
    /// <param name="levelName">Имя уровня этажа, на котором построены стены.</param>
    /// <param name="areaSquareMeters">Площадь выбранной плиты, м².</param>
    /// <param name="perimeterMeters">Суммарная длина построенных стен (периметр), м.</param>
    /// <param name="createdElementIds">Id стен, построенных плагином в активном документе.</param>
    /// <param name="source">Источник периметра: «плита КР» (живая геометрия), «объединённый контур плит КР» или «контур плиты из связи».</param>
    /// <param name="note">Примечание к измерению (например, почему периметр приблизительный).</param>
    /// <param name="corpus">Корпус плиты из параметра «Demo_Номер корпуса»; может быть <see langword="null" />.</param>
    public TepPlinthPerimeterMeasure(
        string documentKey,
        IReadOnlyList<long> elementIds,
        int floorNumber,
        string? levelName,
        double areaSquareMeters,
        double perimeterMeters,
        IReadOnlyList<long> createdElementIds,
        string source,
        string? note = null,
        string? corpus = null)
    {
        DocumentKey = documentKey;
        ElementIds = elementIds ?? Array.Empty<long>();
        FloorNumber = floorNumber;
        LevelName = levelName;
        AreaSquareMeters = areaSquareMeters;
        PerimeterMeters = perimeterMeters;
        CreatedElementIds = createdElementIds ?? Array.Empty<long>();
        Source = source;
        Note = note;
        Corpus = corpus;
    }

    /// <summary>Ключ документа, из которого взята плита.</summary>
    public string DocumentKey { get; }

    /// <summary>
    ///     Id плит КР в их документе; у объединённой плиты этажа — все плиты, по общему контуру которых
    ///     построена стена.
    /// </summary>
    public IReadOnlyList<long> ElementIds { get; }

    /// <summary>Номер этажа, на уровне которого построена стена.</summary>
    public int FloorNumber { get; }

    /// <summary>Имя уровня этажа, на котором построены стены.</summary>
    public string? LevelName { get; }

    /// <summary>Площадь выбранной плиты, м².</summary>
    public double AreaSquareMeters { get; }

    /// <summary>Суммарная длина построенных стен (периметр), м.</summary>
    public double PerimeterMeters { get; }

    /// <summary>Id стен, построенных плагином в активном документе.</summary>
    public IReadOnlyList<long> CreatedElementIds { get; }

    /// <summary>Источник периметра: «плита КР» (живая геометрия), «объединённый контур плит КР» или «контур плиты из связи».</summary>
    public string Source { get; }

    /// <summary>Примечание к измерению (например, почему периметр приблизительный).</summary>
    public string? Note { get; }

    /// <summary>Корпус плиты из параметра «Demo_Номер корпуса»; может быть <see langword="null" />.</summary>
    public string? Corpus { get; }

    /// <summary>Периметр получен: измерение содержит положительную длину.</summary>
    public bool HasValue => PerimeterMeters > 0;
}
